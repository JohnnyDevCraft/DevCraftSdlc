namespace DevCraft.Core.Speech;

/// <summary>A backend's availability check: Detected when it can try to speak, otherwise Unavailable with guidance.</summary>
public sealed record SpeechProbe(SpeechAvailabilityState State, string? Reason = null, string? Guidance = null)
{
    public static SpeechProbe Detected { get; } = new(SpeechAvailabilityState.Detected);
}
