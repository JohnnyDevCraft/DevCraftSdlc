namespace DevCraft.Core.Migration;

/// <summary>Everything one Version 1 situational store holds, in the neutral shape the mapper takes.</summary>
public sealed record V1SituationRows(
    IReadOnlyList<V1PersonRow> People,
    IReadOnlyList<V1SituationRow> LogEntries,
    IReadOnlyList<V1SituationRow> Summaries);
