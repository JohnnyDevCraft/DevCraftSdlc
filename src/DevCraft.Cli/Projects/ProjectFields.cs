namespace DevCraft.Cli.Projects;

/// <summary>The Project's text fields the CLI shows, edits and hands to agents (Beta 12 TASK-050, TASK-053).</summary>
public static class ProjectFields
{
    public static readonly ProjectField Description = new("description", "Description", "DESCRIPTION.md");
    public static readonly ProjectField Architecture = new("architecture", "Architecture", "ARCH.md");
    public static readonly ProjectField Discovery = new("discovery", "Discovery", "DISCOVERY.md");
    public static readonly ProjectField Theme = new("theme", "Theme", "THEME.md");
    public static readonly ProjectField Design = new("design", "Design", "DESIGN.md");
    public static readonly ProjectField Standards = new("standards", "Standards", "STANDARDS.md");
    public static readonly ProjectField Model = new("model", "Model", "MODEL.md");
    public static readonly ProjectField Governance = new("governance", "Governance", "GOV.md");

    /// <summary>The seven project documents, in the UI's order.</summary>
    public static readonly IReadOnlyList<ProjectField> Documents = [Architecture, Discovery, Theme, Design, Standards, Model, Governance];

    /// <summary>Every field an interactive flow hands back: the description and the seven documents.</summary>
    public static readonly IReadOnlyList<ProjectField> Handback = [Description, .. Documents];
}
