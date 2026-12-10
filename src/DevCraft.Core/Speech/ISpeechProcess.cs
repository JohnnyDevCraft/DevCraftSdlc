namespace DevCraft.Core.Speech;

/// <summary>Runs a speech process to its end; cancellation kills it. Tests use a fake, so no test starts a real process.</summary>
public interface ISpeechProcess
{
    Task<SpeechProcessExit> RunAsync(SpeechProcessRequest request, CancellationToken cancellationToken);
}
