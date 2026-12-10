namespace DevCraft.Core.Speech;

/// <summary>What DevCraft knows about speech output (WI-140 R7.4). It never claims audible output it cannot verify.</summary>
public enum SpeechAvailabilityState
{
    /// <summary>No backend can speak; a reason and setup guidance say why.</summary>
    Unavailable,

    /// <summary>The backend was found, but no playback has been confirmed.</summary>
    Detected,

    /// <summary>The last playback finished without error.</summary>
    Verified,
}
