using System.Collections.Concurrent;
using DevCraft.Core.Speech;

namespace DevCraft.Core.Tests.Speech;

/// <summary>
/// A controllable backend: each utterance waits for the test to finish it, so ordering, overlap and cancellation are
/// proven without sound or timing guesses.
/// </summary>
public sealed class FakeSpeechBackend : ISpeechBackend
{
    private readonly ConcurrentQueue<(string Text, TaskCompletionSource<SpeechResult> Done)> _playing = new();
    private int _active;

    public string Name => "Fake";

    public SpeechProbe ProbeResult { get; set; } = SpeechProbe.Detected;

    public List<string> Spoken { get; } = [];

    public int MaxConcurrent { get; private set; }

    /// <summary>Utterances whose playback was canceled.</summary>
    public List<string> Canceled { get; } = [];

    public Exception? Throw { get; set; }

    /// <summary>Completes each utterance at once with this result instead of waiting.</summary>
    public SpeechResult? AutoComplete { get; set; }

    public SpeechProbe Probe() => ProbeResult;

    public async Task<SpeechResult> SpeakAsync(string text, CancellationToken cancellationToken)
    {
        lock (Spoken)
        {
            Spoken.Add(text);
        }

        if (Throw is { } exception)
        {
            throw exception;
        }

        if (AutoComplete is { } result)
        {
            return result;
        }

        var done = new TaskCompletionSource<SpeechResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        _playing.Enqueue((text, done));
        MaxConcurrent = Math.Max(MaxConcurrent, Interlocked.Increment(ref _active));
        try
        {
            return await done.Task.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            lock (Spoken)
            {
                Canceled.Add(text);
            }

            throw;
        }
        finally
        {
            Interlocked.Decrement(ref _active);
        }
    }

    /// <summary>Finishes the oldest playing utterance.</summary>
    public void Finish(SpeechResult? result = null)
    {
        if (_playing.TryDequeue(out var item))
        {
            item.Done.TrySetResult(result ?? SpeechResult.Played);
        }
    }
}
