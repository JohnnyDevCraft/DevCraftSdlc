using DevCraft.Core.Speech;

namespace DevCraft.Service.Tests.Announce;

/// <summary>
/// The service's speech in tests (WI-140 R7.6): records what would be said and never makes a sound. Utterances finish at
/// once unless <see cref="Hold"/> is set, when each waits for <see cref="Release"/>.
/// </summary>
public sealed class TestSpeechBackend : ISpeechBackend
{
    private readonly List<TaskCompletionSource<SpeechResult>> _held = [];

    public string Name => "Test speech";

    public SpeechProbe ProbeResult { get; set; } = SpeechProbe.Detected;

    public bool Hold { get; set; }

    public List<string> Spoken { get; } = [];

    public List<string> Canceled { get; } = [];

    public SpeechProbe Probe() => ProbeResult;

    public async Task<SpeechResult> SpeakAsync(string text, CancellationToken cancellationToken)
    {
        TaskCompletionSource<SpeechResult>? held = null;
        lock (_held)
        {
            Spoken.Add(text);
            if (Hold)
            {
                held = new TaskCompletionSource<SpeechResult>(TaskCreationOptions.RunContinuationsAsynchronously);
                _held.Add(held);
            }
        }

        if (held is null)
        {
            return SpeechResult.Played;
        }

        try
        {
            return await held.Task.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            lock (_held)
            {
                Canceled.Add(text);
            }

            throw;
        }
    }

    /// <summary>Finishes every held utterance and stops holding.</summary>
    public void Release()
    {
        lock (_held)
        {
            Hold = false;
            _held.ForEach(h => h.TrySetResult(SpeechResult.Played));
            _held.Clear();
        }
    }

    public List<string> SpokenSnapshot()
    {
        lock (_held)
        {
            return Spoken.ToList();
        }
    }
}
