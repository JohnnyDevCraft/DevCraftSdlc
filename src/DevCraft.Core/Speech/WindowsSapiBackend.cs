namespace DevCraft.Core.Speech;

/// <summary>
/// Windows: Windows PowerShell 5.1 by full path hosting System.Speech with one constant script; the text travels only in
/// the child's <see cref="TextVariable"/> environment variable, never in the arguments or the script (WI-140 R7.2, R7.3).
/// Canceling kills PowerShell, which stops the sound.
/// </summary>
public sealed class WindowsSapiBackend(ISpeechProcess process, string? systemDirectory = null, Func<string, bool>? fileExists = null) : ISpeechBackend
{
    public const string TextVariable = "DEVCRAFT_ANNOUNCE_TEXT";

    /// <summary>The only script ever run. It is a constant: no text is interpolated into it.</summary>
    public const string Script =
        "$ErrorActionPreference='Stop'; Add-Type -AssemblyName System.Speech; $s = New-Object System.Speech.Synthesis.SpeechSynthesizer; try { $s.Speak($env:DEVCRAFT_ANNOUNCE_TEXT) } finally { $s.Dispose() }";

    public const string Guidance = "DevCraft uses Windows PowerShell and the Windows speech voices. Check that a default voice is set in Settings > Time & language > Speech.";

    private readonly Func<string, bool> _exists = fileExists ?? File.Exists;

    public string PowerShellPath { get; } = Path.Combine(systemDirectory ?? Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");

    public string Name => "Windows speech";

    public SpeechProbe Probe() => _exists(PowerShellPath)
        ? SpeechProbe.Detected
        : new SpeechProbe(SpeechAvailabilityState.Unavailable, "Windows PowerShell 5.1 was not found.", Guidance);

    public async Task<SpeechResult> SpeakAsync(string text, CancellationToken cancellationToken)
    {
        var request = new SpeechProcessRequest(
            PowerShellPath,
            ["-NoLogo", "-NoProfile", "-NonInteractive", "-Command", Script],
            Environment: new Dictionary<string, string> { [TextVariable] = text });
        var exit = await process.RunAsync(request, cancellationToken);
        return exit.ExitCode == 0
            ? SpeechResult.Played
            : new SpeechResult(SpeechResultKind.Failed, $"Windows speech exited with code {exit.ExitCode}. {exit.StandardError}".Trim());
    }
}
