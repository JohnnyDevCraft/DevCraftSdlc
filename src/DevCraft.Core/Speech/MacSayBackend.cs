namespace DevCraft.Core.Speech;

/// <summary>
/// macOS: <c>/usr/bin/say</c> with no arguments and the text on stdin (a text argument starting with "-" would fail), at the
/// system voice and rate (WI-140 R7.2). Canceling kills <c>say</c>, which stops the sound.
/// </summary>
public sealed class MacSayBackend(ISpeechProcess process, Func<string, bool>? fileExists = null) : ISpeechBackend
{
    public const string SayPath = "/usr/bin/say";

    public const string Guidance = "DevCraft uses the macOS say command. Check that /usr/bin/say exists and that a system voice is set in System Settings > Accessibility > Spoken Content.";

    private readonly Func<string, bool> _exists = fileExists ?? File.Exists;

    public string Name => "macOS say";

    public SpeechProbe Probe() => _exists(SayPath)
        ? SpeechProbe.Detected
        : new SpeechProbe(SpeechAvailabilityState.Unavailable, "The say command was not found.", Guidance);

    public async Task<SpeechResult> SpeakAsync(string text, CancellationToken cancellationToken)
    {
        var exit = await process.RunAsync(new SpeechProcessRequest(SayPath, [], StdinText: text), cancellationToken);
        return exit.ExitCode == 0
            ? SpeechResult.Played
            : new SpeechResult(SpeechResultKind.Failed, $"say exited with code {exit.ExitCode}. {exit.StandardError}".Trim());
    }
}
