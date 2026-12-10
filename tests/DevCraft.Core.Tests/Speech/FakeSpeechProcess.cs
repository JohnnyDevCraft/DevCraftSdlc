using DevCraft.Core.Speech;

namespace DevCraft.Core.Tests.Speech;

/// <summary>Records the process requests a backend makes and answers with a set exit; nothing is started.</summary>
public sealed class FakeSpeechProcess : ISpeechProcess
{
    public List<SpeechProcessRequest> Requests { get; } = [];

    public SpeechProcessExit Exit { get; set; } = new(0);

    public Task<SpeechProcessExit> RunAsync(SpeechProcessRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Task.FromResult(Exit);
    }
}
