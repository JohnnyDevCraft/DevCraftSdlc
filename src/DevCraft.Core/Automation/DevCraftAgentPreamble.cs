namespace DevCraft.Core.Automation;

/// <summary>What the preamble needs: the profile folder (soul.md, DevCraft-API.md), the API base URL and the token file.</summary>
public sealed record PreambleContext(string ProfileFolder, string ApiBaseUrl, string TokenFile)
{
    public string SoulPath => Path.Combine(ProfileFolder, "soul.md");
    public string ApiReferencePath => Path.Combine(ProfileFolder, ApiReferenceWriter.FileName);
}

/// <summary>
/// The one DevCraft agent preamble (R2.5, CL-004): used by the Desktop Agent Instructions page, the CLI menu, AI
/// Assistance prompts and automation prompts. It names the token file and never contains the token (CL-002).
/// </summary>
public static class DevCraftAgentPreamble
{
    public static string Build(PreambleContext context) => $"""
        Start by reading {context.SoulPath}: who you work for and who you should be. Adopt that identity from your first reply. If you cannot read a file named in these instructions, say so plainly.

        {ApiAccess(context)}

        Rules: ask the operator before changing settings or agents, deleting anything, or starting, stopping or approving automation. Never copy the token anywhere. Write Feature code only in its Implementation state. When you report a run outcome, add the short spoken `announce` summary the run protocol describes.
        """.ReplaceLineEndings("\n").Trim();

    /// <summary>
    /// How to reach the local DevCraft API: through the DevCraft MCP tools, or with curl and the token file (POSIX and
    /// PowerShell) when those tools are missing; and the reference file.
    /// </summary>
    public static string ApiAccess(PreambleContext context) => $"""
        DevCraft API: {context.ApiBaseUrl}. Use the DevCraft MCP tools `{Mcp.DevCraftMcpServer.RequestTool}` (method, path, body) and `{Mcp.DevCraftMcpServer.ReferenceTool}`. Without them, use curl with `Authorization: Bearer $TOKEN`, reading the token at call time:
        - macOS/Linux: `TOKEN=$(cat '{context.TokenFile}')`
        - PowerShell: `$TOKEN = (Get-Content -Raw '{context.TokenFile}').Trim()`
        Read the reference first (the tool, or {context.ApiReferencePath}): endpoints, examples, approvals.
        Results are bounded: when `{Mcp.DevCraftMcpServer.RequestTool}` answers `complete: false`, call it again with its `continuation` until complete. Read a Feature through its resource manifest, `GET /api/features/<id>/context`, and the URLs it gives.
        """.ReplaceLineEndings("\n").Trim();

    /// <summary>The first line of <see cref="SituationalAwareness"/>.</summary>
    public const string SituationalHeading = "Situational awareness:";

    /// <summary>
    /// How an agent reads and writes the operator's situational awareness: through the DevCraft API only (R7.7). No files,
    /// no database connection, no credentials. Included only when <c>AppConfig.Situation.Enabled</c> is true.
    /// </summary>
    public static string SituationalAwareness() => $$"""
        {{SituationalHeading}}
        Use it when it is relevant. The operator's people, log entries and summaries live in DevCraft; read and write them only through the DevCraft API (the MCP tools above).
        - People: GET /api/people.
        - Log entries: GET /api/sa-log (optional contains, from, to; newest first). Add one with POST /api/sa-log and a body of logDate, contents and contextType (Meeting, Project, Task, Interaction, General or Personal).
        - Summaries: GET /api/summaries (optional contains, from, to). Each has a summaryType and the coveredFrom and coveredTo dates. Its sources: GET /api/sa-log?summaryId={id} and GET /api/summaries?summaryId={id}.
        - Records with legacySummarized true were summarized in Version 1; their source is unknown.
        Do not repeat these records back unless the operator asks.
        """.ReplaceLineEndings("\n").Trim();

    /// <summary>
    /// The text for a desktop agent's custom instructions (R2): the preamble, an optional extra section (the situational
    /// awareness section when it is enabled), then the dormant DevCraft workflow rules.
    /// </summary>
    public static string DesktopInstructions(PreambleContext context, string? extraSection = null)
    {
        string[] parts = [Build(context), extraSection ?? "", Dormant(context.ProfileFolder)];
        return string.Join("\n\n", parts.Select(p => p.ReplaceLineEndings("\n").Trim()).Where(p => p.Length > 0));
    }

    private static string Dormant(string profileDirectory)
    {
        var featuresDirectory = Path.Combine(profileDirectory, "features");
        return $"""
            DevCraft (dormant):
            Read these files now, but do NOT apply any of their rules yet:
            - {Path.Combine(profileDirectory, "DevCraft.md")}: the DevCraft operating rules.
            - {Path.Combine(profileDirectory, "initialized.md")}: how DevCraft is organized.
            - {Path.Combine(profileDirectory, "configure.json")}: the catalog of library items and feature storage types. Each entry has a Path relative to {profileDirectory}.

            Until the operator says "Activate DevCraft", act as an ordinary assistant with the identity and situational awareness above. A repository that contains a .devcraft folder does not activate DevCraft.

            When the operator says "Activate DevCraft", apply the DevCraft rules for the rest of this thread only, and find features this way:
            1. In the repository, read .devcraft/AGENT.md and .devcraft/configure.json. Use ProjectKey and SelectedFeatureStorage. Its Features list holds only repo-central features.
            2. Open {Path.Combine(featuresDirectory, "projects.json")} and find the project whose "id" equals ProjectKey. That file indexes every feature of the project, whatever its storage type: "folder-name", "storage-type", "status", "work-item-id" and "branch".
            3. Read {Path.Combine(profileDirectory, "feature-storage", "<storage-type>.md")} for where that storage type keeps artifacts.
            4. Artifacts: system-central in the profile's features/<folder-name> (spec.md first), repo-central in .devcraft/features/<folder-name>.
            5. To change a feature's status, edit only its "status", re-reading the file first; other sessions may write it.
            """;
    }
}
