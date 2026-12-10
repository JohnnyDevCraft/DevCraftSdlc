namespace DevCraft.Core.Speech;

/// <summary>A snapshot of speech availability for status routes and clients (WI-140 R7.4, R9.2).</summary>
public sealed record SpeechStatus(
    string Backend,
    SpeechAvailabilityState State,
    string? Reason,
    string? Guidance,
    string? LastResult,
    string? LastError);
