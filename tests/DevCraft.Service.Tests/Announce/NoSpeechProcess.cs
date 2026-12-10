using DevCraft.Core.Speech;

namespace DevCraft.Service.Tests.Announce;

/// <summary>Fails loudly if anything in a test tries to start a real speech process (WI-140: no test starts one).</summary>
public sealed class NoSpeechProcess : ISpeechProcess
{
    public Task<SpeechProcessExit> RunAsync(SpeechProcessRequest request, CancellationToken cancellationToken) =>
        throw new InvalidOperationException($"A test tried to start a speech process: {request.FileName}");
}
