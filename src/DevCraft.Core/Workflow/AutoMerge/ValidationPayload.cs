using System.Text.Json;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Workflow.AutoMerge;

/// <summary>
/// What one Build &amp; Test run validates and what came of it (WI-145 R34), kept on the run. The result is DevCraft's own
/// decision, made once after the run ended; null until then.
/// </summary>
public sealed record ValidationPayload(string Branch, string Head, string BaseBranch, string BaseCommit, string Tree, string Copy, string Folder, string FolderHead)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>True when <see cref="Folder"/> is a temporary folder DevCraft made, not the Feature's copy.</summary>
    public bool Temporary => Folder != Copy;

    /// <summary>The agent's own words: <c>finished</c> or <c>blocked</c>.</summary>
    public string? Outcome { get; init; }

    public string? Comment { get; init; }

    /// <summary>Test counts the agent reported. Shown as such, never part of the decision (P7).</summary>
    public int? TestsPassed { get; init; }

    public int? TestsFailed { get; init; }

    public bool? Passed { get; init; }

    /// <summary>Why it failed.</summary>
    public string? Reason { get; init; }

    /// <summary>The operator pressed Run, so this failure no longer counts (R49).</summary>
    public bool Retried { get; init; }

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static ValidationPayload? Of(AgentRun run) =>
        run.Kind != AgentRunKind.BuildTest || string.IsNullOrEmpty(run.Payload) ? null : JsonSerializer.Deserialize<ValidationPayload>(run.Payload, Json);
}
