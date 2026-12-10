using DevCraft.Core.Speech;
using Microsoft.Extensions.Logging;

namespace DevCraft.Core.Tests.Speech;

/// <summary>One utterance at a time, never blocking, with disable and failure rules (WI-140 R8, Analysis A15).</summary>
public sealed class SpeechQueueTests : IAsyncDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    private readonly FakeSpeechBackend _backend = new();
    private readonly RecordingServiceLog _log = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly SpeechQueue _queue;
    private readonly Task _loop;
    private readonly List<TaskCompletionSource<string>> _starts = [];
    private int _started;

    public SpeechQueueTests() : this(null)
    {
    }

    private SpeechQueueTests(TimeSpan? timeout, int capacity = SpeechQueue.Capacity, bool run = true)
    {
        _queue = new SpeechQueue(_backend, _log, timeout, capacity);
        for (var i = 0; i < 100; i++)
        {
            _starts.Add(new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));
        }

        _queue.Started += u => _starts[Interlocked.Increment(ref _started) - 1].TrySetResult(u.Text);
        _queue.SetEnabled(true);
        _loop = run ? _queue.RunAsync(_stop.Token) : Task.CompletedTask;
    }

    private Task<string> Start(int index) => _starts[index].Task.WaitAsync(Wait);

    private async Task<SpeechStatus> Settled(Func<SpeechStatus, bool> done)
    {
        var deadline = DateTime.UtcNow + Wait;
        while (!done(_queue.Availability.Current) && DateTime.UtcNow < deadline)
        {
            await Task.Yield();
            await Task.Delay(5);
        }

        return _queue.Availability.Current;
    }

    // TEST-180
    [Fact]
    public async Task PlaysInFifoOrder()
    {
        _backend.AutoComplete = SpeechResult.Played;
        _queue.Enqueue(new Utterance("one"));
        _queue.Enqueue(new Utterance("two"));
        _queue.Enqueue(new Utterance("three"));

        await Start(2);

        Assert.Equal(["one", "two", "three"], _backend.Spoken);
    }

    // TEST-181
    [Fact]
    public async Task NeverOverlaps_WaitsForCompletion()
    {
        _queue.Enqueue(new Utterance("one"));
        _queue.Enqueue(new Utterance("two"));
        await Start(0);
        await Task.Delay(50);
        Assert.False(_starts[1].Task.IsCompleted);

        _backend.Finish();
        await Start(1);
        _backend.Finish();

        Assert.Equal(1, _backend.MaxConcurrent);
    }

    // TEST-182
    [Fact]
    public async Task Enqueue_DoesNotBlockWhileSpeaking()
    {
        _queue.Enqueue(new Utterance("long"));
        await Start(0);

        var accepted = Enumerable.Range(0, 10).Select(i => _queue.Enqueue(new Utterance("next " + i))).ToList();

        Assert.All(accepted, Assert.True);
        _backend.Finish();
    }

    // TEST-183
    [Fact]
    public async Task Disable_ClearsPendingAndCancelsCurrent()
    {
        _queue.Enqueue(new Utterance("playing"));
        _queue.Enqueue(new Utterance("pending"));
        await Start(0);

        _queue.SetEnabled(false);
        _queue.SetEnabled(true);
        _queue.Enqueue(new Utterance("after"));

        Assert.Equal("after", await Start(1));
        Assert.DoesNotContain("pending", _backend.Spoken);
        Assert.Equal(["playing"], _backend.Canceled);
        _backend.Finish();
    }

    [Fact]
    public async Task DisableThenEnable_ItemsQueuedBeforeDisableStaySkipped()
    {
        await using var idle = new SpeechQueueTests(null, run: false);
        idle._backend.AutoComplete = SpeechResult.Played;
        idle._queue.Enqueue(new Utterance("old one"));
        idle._queue.Enqueue(new Utterance("old two"));

        idle._queue.SetEnabled(false);
        idle._queue.SetEnabled(true);
        idle._queue.Enqueue(new Utterance("new"));
        _ = idle._queue.RunAsync(idle._stop.Token);

        Assert.Equal("new", await idle.Start(0));
        Assert.Equal(["new"], idle._backend.Spoken);
    }

    [Fact]
    public void Disabled_AutomaticRefused()
    {
        _queue.SetEnabled(false);

        Assert.False(_queue.Enqueue(new Utterance("no")));
    }

    // TEST-184
    [Fact]
    public async Task TestUtterance_PlaysWhileDisabled_NoOverlap()
    {
        _queue.SetEnabled(false);

        Assert.True(_queue.Enqueue(new Utterance("test one", IsTest: true)));
        Assert.True(_queue.Enqueue(new Utterance("test two", IsTest: true)));
        await Start(0);
        await Task.Delay(50);
        Assert.False(_starts[1].Task.IsCompleted);
        _backend.Finish();
        await Start(1);
        _backend.Finish();

        Assert.Equal(1, _backend.MaxConcurrent);
        Assert.False(_queue.Enabled);
    }

    // TEST-190
    [Fact]
    public async Task Disable_KeepsPendingAndPlayingTestAnnouncement()
    {
        _queue.Enqueue(new Utterance("test", IsTest: true));
        _queue.Enqueue(new Utterance("automatic"));
        _queue.Enqueue(new Utterance("second test", IsTest: true));
        await Start(0);

        _queue.SetEnabled(false);
        await Task.Delay(50);
        _backend.Finish();

        Assert.Equal("second test", await Start(1));
        _backend.Finish();
        Assert.DoesNotContain("automatic", _backend.Spoken);
        Assert.Empty(_backend.Canceled);
        Assert.Equal(SpeechAvailabilityState.Verified, (await Settled(s => s.State == SpeechAvailabilityState.Verified)).State);
    }

    // TEST-185
    [Fact]
    public async Task BackendThrows_LoggedQueueContinues()
    {
        _backend.Throw = new InvalidOperationException("audio device gone");
        _queue.Enqueue(new Utterance("one"));
        await Start(0);
        await Settled(s => s.LastError is not null);
        _backend.Throw = null;
        _backend.AutoComplete = SpeechResult.Played;

        _queue.Enqueue(new Utterance("two"));

        Assert.Equal("two", await Start(1));
        Assert.Contains(_log.Entries, e => e.Category == "Announce" && e.Level == LogLevel.Warning && e.Message.Contains("audio device gone"));
    }

    // TEST-186
    [Fact]
    public async Task Timeout_CancelsAndRecordsFailure()
    {
        await using var short_ = new SpeechQueueTests(TimeSpan.FromMilliseconds(50));
        short_._queue.Enqueue(new Utterance("stuck"));

        var status = await short_.Settled(s => s.LastError is not null);

        Assert.Equal(SpeechAvailabilityState.Detected, status.State);
        Assert.Contains("did not finish", status.LastError);
    }

    // TEST-187
    [Fact]
    public async Task Full_DropsOldestAndLogs()
    {
        await using var small = new SpeechQueueTests(null, capacity: 2, run: false);

        small._queue.Enqueue(new Utterance("a"));
        small._queue.Enqueue(new Utterance("b"));
        small._queue.Enqueue(new Utterance("c"));
        small._backend.AutoComplete = SpeechResult.Played;
        _ = small._queue.RunAsync(small._stop.Token);

        await small.Start(1);
        Assert.Equal(["b", "c"], small._backend.Spoken);
        Assert.Contains(small._log.Entries, e => e.Message.Contains("dropped"));
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _loop;
        _stop.Dispose();
    }
}
