namespace DevCraft.Core.Speech;

/// <summary>The end of one utterance; <see cref="Error"/> explains a failure, <see cref="Guidance"/> an Unavailable one.</summary>
public sealed record SpeechResult(SpeechResultKind Kind, string? Error = null, string? Guidance = null)
{
    public static SpeechResult Played { get; } = new(SpeechResultKind.Played);

    public static SpeechResult Canceled { get; } = new(SpeechResultKind.Canceled);
}
