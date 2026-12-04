using DevCraft.Cli;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>A Version 1 store that returns a fixed snapshot, so the MongoDB path of migrate runs without MongoDB.</summary>
internal sealed class FakeSituationStore(SituationSnapshot snapshot) : ISituationStore
{
    public bool? UncompressedOnly { get; private set; }

    public SituationSnapshot Read(bool uncompressedOnly)
    {
        UncompressedOnly = uncompressedOnly;
        return snapshot;
    }

    public void AddPerson(SituationPerson person) => throw new InvalidOperationException("migrate must not write the Version 1 store.");

    public void UpsertPerson(SituationPerson person) => throw new InvalidOperationException("migrate must not write the Version 1 store.");

    public void AddLogEntry(SituationLogEntry logEntry) => throw new InvalidOperationException("migrate must not write the Version 1 store.");

    public void UpsertLogEntry(SituationLogEntry logEntry) => throw new InvalidOperationException("migrate must not write the Version 1 store.");

    public void AddSummary(SituationSummary summary) => throw new InvalidOperationException("migrate must not write the Version 1 store.");

    public void UpsertSummary(SituationSummary summary) => throw new InvalidOperationException("migrate must not write the Version 1 store.");

    public void CompleteCompression(IReadOnlyList<string> logEntryIds, IReadOnlyList<string> summaryIds) =>
        throw new InvalidOperationException("migrate must not write the Version 1 store.");

    public void Replace(SituationSnapshot snapshot) => throw new InvalidOperationException("migrate must not write the Version 1 store.");
}
