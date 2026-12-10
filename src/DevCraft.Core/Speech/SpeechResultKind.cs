namespace DevCraft.Core.Speech;

/// <summary>How one utterance ended (WI-140 R7.1).</summary>
public enum SpeechResultKind
{
    Played,
    Failed,
    Unavailable,
    Canceled,
    TimedOut,
}
