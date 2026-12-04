using System.Text.Json;
using System.Text.Json.Nodes;

namespace DevCraft.Cli.Projects;

/// <summary>
/// Maps a headless project agent's JSON to Project fields with the Research Topic 10 mapping (Beta 12 TASK-054):
/// ARCH, DISCOVERY, THEME, DESIGN, MODEL and GOV to their fields; the README overview to a short description; project
/// facts to standards under "Project conventions"; the constitution path and MD5 to a "SpecKit Constitution" section
/// of governance. AGENT.md workflow state and working agreements are never stored.
/// </summary>
public static class ProjectDocumentMapping
{
    public const string ConventionsHeading = "Project conventions";
    public const string ConstitutionHeading = "SpecKit Constitution";
    public const int DescriptionLimit = 280;

    private static readonly Dictionary<string, ProjectField> Files = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ARCH.md"] = ProjectFields.Architecture,
        ["DISCOVERY.md"] = ProjectFields.Discovery,
        ["THEME.md"] = ProjectFields.Theme,
        ["DESIGN.md"] = ProjectFields.Design,
        ["MODEL.md"] = ProjectFields.Model,
        ["GOV.md"] = ProjectFields.Governance,
    };

    /// <summary>The field values to save, the files that were ignored, and the agent's summary.</summary>
    public static (Dictionary<string, string?> Values, List<string> Ignored, string Summary) Map(
        JsonElement reply, JsonObject current, IReadOnlyCollection<string> allowed, string? constitutionSection)
    {
        Dictionary<string, string?> values = [];
        List<string> ignored = [];
        if (reply.TryGetProperty("files", out JsonElement files) && files.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement file in files.EnumerateArray())
            {
                string name = file.TryGetProperty("name", out JsonElement n) ? n.GetString() ?? "" : "";
                string content = file.TryGetProperty("content", out JsonElement c) ? c.GetString() ?? "" : "";
                if (!allowed.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    ignored.Add(name);
                }
                else if (Files.TryGetValue(name, out ProjectField? field))
                {
                    values[field.Key] = content;
                }
                else if (name.Equals("README.md", StringComparison.OrdinalIgnoreCase))
                {
                    values[ProjectFields.Description.Key] = Overview(content);
                }
            }
        }

        if (reply.TryGetProperty("projectConventions", out JsonElement conventions) && conventions.ValueKind == JsonValueKind.String
            && conventions.GetString() is { Length: > 0 } facts && facts.Trim().Length > 0)
        {
            values[ProjectFields.Standards.Key] = MarkdownSection.Upsert(current[ProjectFields.Standards.Key]?.GetValue<string>(), ConventionsHeading, facts);
        }

        if (constitutionSection is not null)
        {
            string governance = values.TryGetValue(ProjectFields.Governance.Key, out string? fromAgent) && fromAgent is not null
                ? fromAgent
                : current[ProjectFields.Governance.Key]?.GetValue<string>() ?? "";
            values[ProjectFields.Governance.Key] = MarkdownSection.UpsertLast(governance, ConstitutionHeading, constitutionSection);
        }

        string summary = reply.TryGetProperty("summary", out JsonElement s) && s.ValueKind == JsonValueKind.String ? s.GetString() ?? "" : "";
        return (values, ignored, summary);
    }

    /// <summary>The first paragraph of the README that is not a heading, on one line, kept short for project lists in prompts.</summary>
    public static string Overview(string readme)
    {
        string[] paragraphs = readme.Replace("\r\n", "\n", StringComparison.Ordinal).Split("\n\n", StringSplitOptions.RemoveEmptyEntries);
        string first = paragraphs
            .Select(p => string.Join(' ', p.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#'))))
            .FirstOrDefault(p => p.Length > 0) ?? "";
        return first.Length <= DescriptionLimit ? first : first[..(DescriptionLimit - 3)].TrimEnd() + "...";
    }

    public static string ConstitutionSection(string relativePath, string md5) => $"- Path: `{relativePath}`\n- MD5: `{md5}`";

    public static string? RecordedMd5(string? governance)
    {
        string? section = MarkdownSection.Read(governance, ConstitutionHeading);
        string? line = section?.Split('\n').FirstOrDefault(l => l.TrimStart().StartsWith("- MD5:", StringComparison.Ordinal));
        return line?.Split('`', StringSplitOptions.RemoveEmptyEntries).ElementAtOrDefault(1)?.Trim();
    }
}
