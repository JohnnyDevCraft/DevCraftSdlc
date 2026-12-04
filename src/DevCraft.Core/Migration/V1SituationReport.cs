namespace DevCraft.Core.Migration;

/// <summary>What a Version 1 situational awareness import did (R7.14, TASK-075). Returned by the API and by <c>devcraft migrate</c>.</summary>
public sealed class V1SituationReport
{
    public string ProfileFolder { get; init; } = "";

    /// <summary>The scale the orphan and top-level counts were measured against.</summary>
    public string Scale { get; set; } = "";

    public int PeopleAdded { get; set; }
    public int LogEntriesAdded { get; set; }
    public int SummariesAdded { get; set; }

    /// <summary>Rows that already exist and need no change.</summary>
    public int Skipped { get; set; }

    /// <summary>Existing rows the source says were compressed in Version 1; now marked so summarize never takes them.</summary>
    public int MarkedLegacy { get; set; }

    /// <summary>Existing rows the source says were compressed but that have since been rolled up; their link is kept.</summary>
    public int AlreadyRolledUp { get; set; }

    public List<string> AlreadyRolledUpRecords { get; set; } = [];

    /// <summary>Rows with no Version 1 RowId that got an id derived from their content (AN-13).</summary>
    public int DerivedIds { get; set; }

    /// <summary>Uncompressed summaries no level of the scale rolls up (Daily and off-scale types; not the top level).</summary>
    public int OrphanSummaries { get; set; }

    /// <summary>Uncompressed summaries of the scale's top level, which is terminal by design (informational).</summary>
    public int TopLevelSummaries { get; set; }

    public List<string> Errors { get; set; } = [];
}
