using System.Threading.Channels;
using DevCraft.Core.Logging;
using Microsoft.Extensions.Logging;

namespace DevCraft.Core.Speech;

/// <summary>
/// The one playback owner's FIFO (WI-140 R8): one utterance at a time, each awaited to its end with a timeout; enqueueing
/// never blocks. Turning Announce off raises a generation, so pending automatic utterances are skipped, and cancels the
/// current one when it is automatic; a Test Announcement is never cleared (Analysis A15) and plays while Announce is off
/// (R8.4). Every failure is logged and reflected in availability (R8.5). When full, the oldest pending item is dropped.
/// </summary>
public sealed class SpeechQueue : IUtteranceQueue
{
    public const int Capacity = 50;

    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(60);

    private sealed record Item(Utterance Utterance, long Generation);

    private readonly ISpeechBackend _backend;
    private readonly IServiceActivityLog _log;
    private readonly TimeSpan _timeout;
    private readonly Channel<Item> _channel;
    private readonly object _gate = new();
    private long _generation;
    private bool _enabled;
    private Item? _playing;
    private CancellationTokenSource? _current;
    private bool _canceledByDisable;

    public SpeechQueue(ISpeechBackend backend, IServiceActivityLog? log = null, TimeSpan? timeout = null, int capacity = Capacity)
    {
        _backend = backend;
        _log = log ?? NullServiceActivityLog.Instance;
        _timeout = timeout ?? DefaultTimeout;
        Availability = new SpeechAvailability(backend.Name);
        _channel = Channel.CreateBounded<Item>(
            new BoundedChannelOptions(capacity) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true },
            dropped => _log.Log(LogLevel.Warning, "Announce", "queue", $"The speech queue is full; an older announcement was dropped ({dropped.Utterance.Text.Length} characters)."));
    }

    public SpeechAvailability Availability { get; }

    public string BackendName => _backend.Name;

    public bool Enabled
    {
        get
        {
            lock (_gate)
            {
                return _enabled;
            }
        }
    }

    /// <summary>Raised when an utterance starts playing; tests read it.</summary>
    public event Action<Utterance>? Started;

    /// <summary>Queues an utterance without waiting. Automatic utterances are refused while Announce is off.</summary>
    public bool Enqueue(Utterance utterance)
    {
        long generation;
        lock (_gate)
        {
            if (!utterance.IsTest && !_enabled)
            {
                return false;
            }

            generation = _generation;
        }

        return _channel.Writer.TryWrite(new Item(utterance, generation));
    }

    /// <summary>Applies the setting at once (R9.1); turning off clears pending automatic speech and stops the current one.</summary>
    public void SetEnabled(bool enabled)
    {
        lock (_gate)
        {
            if (_enabled == enabled)
            {
                return;
            }

            _enabled = enabled;
            if (enabled)
            {
                return;
            }

            _generation++;
            if (_playing is { Utterance.IsTest: false })
            {
                _canceledByDisable = true;
                _current?.Cancel();
            }
        }
    }

    /// <summary>Checks the backend again; used at start and by the status route while Unavailable (Analysis A14).</summary>
    public SpeechStatus Probe()
    {
        try
        {
            Availability.Probed(_backend.Probe());
        }
        catch (Exception exception)
        {
            _log.Log(LogLevel.Warning, "Announce", "probe", $"Speech could not be checked: {exception.Message}", exception);
        }

        return Availability.Current;
    }

    /// <summary>Plays queued utterances one at a time until stopped.</summary>
    public async Task RunAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var item in _channel.Reader.ReadAllAsync(stoppingToken))
            {
                await PlayAsync(item, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task PlayAsync(Item item, CancellationToken stoppingToken)
    {
        CancellationTokenSource current;
        lock (_gate)
        {
            if (!item.Utterance.IsTest && (item.Generation != _generation || !_enabled))
            {
                return;
            }

            current = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            current.CancelAfter(_timeout);
            _current = current;
            _playing = item;
            _canceledByDisable = false;
        }

        SpeechResult result;
        try
        {
            Started?.Invoke(item.Utterance);
            result = await _backend.SpeakAsync(item.Utterance.Text, current.Token);
        }
        catch (OperationCanceledException) when (current.IsCancellationRequested)
        {
            result = stoppingToken.IsCancellationRequested || _canceledByDisable
                ? SpeechResult.Canceled
                : new SpeechResult(SpeechResultKind.TimedOut, $"Speech did not finish within {_timeout.TotalSeconds:0} seconds.");
        }
        catch (Exception exception)
        {
            result = new SpeechResult(SpeechResultKind.Failed, exception.Message);
        }
        finally
        {
            lock (_gate)
            {
                _current = null;
                _playing = null;
            }

            current.Dispose();
        }

        if (result.Kind is SpeechResultKind.Failed or SpeechResultKind.TimedOut or SpeechResultKind.Unavailable)
        {
            _log.Log(LogLevel.Warning, "Announce", "speak", $"An announcement was not spoken: {result.Error}");
        }

        Availability.Played(result);
    }
}
