using DevCraft.Core.Speech;

namespace DevCraft.Core.Tests.Announce;

/// <summary>Keeps queued utterances instead of speaking them.</summary>
public sealed class RecordingUtteranceQueue : IUtteranceQueue
{
    public List<Utterance> Items { get; } = [];

    public bool Enqueue(Utterance utterance)
    {
        Items.Add(utterance);
        return true;
    }
}
