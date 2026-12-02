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

        Rules: ask the operator before changing settings or agents, deleting anything, or starting, stopping or approving automation. Never copy the token anywhere. Write Feature code only in its Implementation state.
        """.ReplaceLineEndings("\n").Trim();

    /// <summary>How to reach the local DevCraft API: base URL, token file (POSIX and PowerShell), and the reference file.</summary>
    public static string ApiAccess(PreambleContext context) => $"""
        DevCraft API: {context.ApiBaseUrl}. Send `Authorization: Bearer $TOKEN`, reading the token from the file at call time:
        - macOS/Linux: `TOKEN=$(cat '{context.TokenFile}')`
        - Windows PowerShell: `$TOKEN = (Get-Content -Raw '{context.TokenFile}').Trim()`
        Read {context.ApiReferencePath} before calling it: endpoints, examples, approvals.
        """.ReplaceLineEndings("\n").Trim();

    /// <summary>
    /// The text for a desktop agent's custom instructions (R2): the preamble, an optional extra section (the CLI's
    /// file-based situational awareness), then the dormant DevCraft workflow rules.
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
            Read these files now so you know DevCraft, but do NOT apply any of their rules yet:
            - {Path.Combine(profileDirectory, "DevCraft.md")}: the DevCraft operating rules.
            - {Path.Combine(profileDirectory, "initialized.md")}: how DevCraft is organized.
            - {Path.Combine(profileDirectory, "configure.json")}: the catalog of skills, standards, architectures, templates, project types, and feature storage types. Each entry has Slug, Name, Description, and a Path relative to {profileDirectory}.

            Until the operator says "Activate DevCraft", behave as an ordinary assistant with the identity and any situational awareness above. A repository that contains a .devcraft folder does not activate DevCraft; do not enforce its states or gates before that prompt.

            When the operator says "Activate DevCraft", apply the DevCraft rules for the rest of this thread only. Then find feature information this way:
            1. In the repository, read .devcraft/AGENT.md and .devcraft/configure.json. Use ProjectKey and SelectedFeatureStorage. Its Features list holds only repo-central features.
            2. Open {Path.Combine(featuresDirectory, "projects.json")} and find the project whose "id" equals ProjectKey. That file indexes every feature of the project, whatever its storage type. Each feature has "slug", "folder-name", "storage-type", "status", "work-item-id", "work-item-title", "external-reference" (the work item URL), and "branch".
            3. Read {Path.Combine(profileDirectory, "feature-storage", "<storage-type>.md")} for where that storage type keeps artifacts.
            4. For system-central features, read the artifacts in the profile's features/<folder-name> folder (spec.md first). Repo-central ones are under the repository's .devcraft/features/<folder-name>.
            5. To change a feature's status, edit only its "status" value, re-reading the file right before; other sessions may be writing it.
            """;
    }
}
