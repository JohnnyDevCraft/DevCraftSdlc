namespace DevCraft.Core.Speech;

/// <summary>Takes utterances without blocking the caller (WI-140 R8.2).</summary>
public interface IUtteranceQueue
{
    /// <summary>Queues the utterance; false when it was not accepted (for example, a Test while one is pending).</summary>
    bool Enqueue(Utterance utterance);
}
