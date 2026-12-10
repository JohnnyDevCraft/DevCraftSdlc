namespace DevCraft.Core.Speech;

/// <summary>Native speech for one platform (WI-140 R7.1). Speaking finishes only when playback ends, fails or is canceled.</summary>
public interface ISpeechBackend
{
    /// <summary>A short name for status, such as "macOS say".</summary>
    string Name { get; }

    SpeechProbe Probe();

    Task<SpeechResult> SpeakAsync(string text, CancellationToken cancellationToken);
}
