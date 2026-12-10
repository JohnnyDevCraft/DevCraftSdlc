namespace DevCraft.Core.Speech;

/// <summary>
/// Linux: Speech Dispatcher's <c>spd-say --wait -- &lt;text&gt;</c>, found by scanning PATH (WI-140 R7.2). Never pipe mode
/// (-e runs "!-!" lines) and never -S or -C, which stop every application's speech. Canceling kills only this client,
/// so the current sentence finishes (Analysis A4).
/// </summary>
public sealed class LinuxSpeechDispatcherBackend(ISpeechProcess process, string? path = null, Func<string, bool>? fileExists = null) : ISpeechBackend
{
    public const string Executable = "spd-say";

    public const string Guidance = "Install speech-dispatcher and a voice such as espeak-ng with your package manager, then check with: spd-say \"test\". DevCraft does not install them.";

    private const string ConnectFailure = "Failed to connect";

    private readonly Func<string, bool> _exists = fileExists ?? File.Exists;
    private readonly string _path = path ?? Environment.GetEnvironmentVariable("PATH") ?? "";

    public string Name => "Speech Dispatcher";

    /// <summary>
    /// The first spd-say on PATH, or null. PATH is read with Linux rules (':' between entries, '/' before the file name)
    /// whatever the host, so the result does not depend on the machine the code runs on, such as a Windows test runner.
    /// </summary>
    public string? Find() => _path.Split(':', StringSplitOptions.RemoveEmptyEntries)
        .Select(folder => $"{folder.TrimEnd('/')}/{Executable}")
        .FirstOrDefault(_exists);

    public SpeechProbe Probe() => Find() is null
        ? new SpeechProbe(SpeechAvailabilityState.Unavailable, "spd-say was not found on PATH.", Guidance)
        : SpeechProbe.Detected;

    public async Task<SpeechResult> SpeakAsync(string text, CancellationToken cancellationToken)
    {
        var executable = Find();
        if (executable is null)
        {
            return new SpeechResult(SpeechResultKind.Unavailable, "spd-say was not found on PATH.", Guidance);
        }

        var exit = await process.RunAsync(new SpeechProcessRequest(executable, ["--wait", "--", text]), cancellationToken);
        if (exit.ExitCode == 0)
        {
            return SpeechResult.Played;
        }

        return exit.StandardError.Contains(ConnectFailure, StringComparison.OrdinalIgnoreCase)
            ? new SpeechResult(SpeechResultKind.Unavailable, "spd-say could not connect to Speech Dispatcher.", Guidance)
            : new SpeechResult(SpeechResultKind.Failed, $"spd-say exited with code {exit.ExitCode}. {exit.StandardError}".Trim());
    }
}
