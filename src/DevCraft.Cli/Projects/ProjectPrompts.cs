namespace DevCraft.Cli.Projects;

/// <summary>Prompts for the adapted project flows (Beta 12 TASK-053 to TASK-055). Nothing tells an agent to write <c>.devcraft</c>.</summary>
public static class ProjectPrompts
{
    public const string DiscoveryTask = "Work on project discovery with the operator: purpose, problems, actors, requirements and use cases.";
    public const string DesignTask = "Work on project design and component design with the operator.";
    public const string ThemeTask = "Work on the project theme with the operator: colors, typography, styles and brand assets.";
    public const string SetupTask = "Work on project setup with the operator: languages, tools, build, branching and setup notes.";

    public static string Interactive(string task, string projectName, string handbackFolder)
    {
        string files = string.Join("\n", ProjectFields.Handback.Select(f => $"- {f.HandbackFile}: the project's {f.Label.ToLowerInvariant()}"));
        return $"""
            {task}

            Project: {projectName}
            Hand-back folder: {handbackFolder}

            The hand-back folder holds the project's current DevCraft fields, one file each:
            {files}

            Edit only the files in the hand-back folder to record the project's details. DevCraft reads them back when this
            session ends and saves the fields the operator confirms. Do not create or edit DevCraft files in the repository
            (no .devcraft folder). Leave a file unchanged when its field should not change.
            """;
    }

    public static string CreateProject(string projectName, string projectTypeName, string projectTypeContent, string targetFolder) => $"""
        Help the operator create the project "{projectName}" in {targetFolder} using the DevCraft project type "{projectTypeName}".

        Project type:
        {projectTypeContent.Trim()}
        """;

    public static string ConstitutionImport(string checkout, string constitutionPath, string changeNote, string currentFields) => Headless(
        $"""
        Import the SpecKit constitution into this project's DevCraft fields.

        SpecKit constitution: {constitutionPath}
        {changeNote}

        Carry the constitution's principles, constraints, technology decisions, quality gates and governance rules into the
        field where each belongs: governance, compliance and quality gates in GOV.md; architecture and technology
        constraints in ARCH.md; data rules in MODEL.md; product purpose in DISCOVERY.md; visual rules in THEME.md; design
        rules in DESIGN.md. Put a short product overview in README.md. Put project facts (languages, tools, branching,
        setup notes) in "projectConventions". Workflow state (project status, discovery stage, active feature) and generic
        working agreements are not stored; leave them out.
        Update content that came from an earlier version of the constitution instead of duplicating it.
        """,
        checkout, currentFields, ["ARCH.md", "DISCOVERY.md", "THEME.md", "DESIGN.md", "MODEL.md", "GOV.md", "README.md"]);

    public static string InferDetails(string checkout, string? constitutionPath, string? specsDirectory, string currentFields)
    {
        List<string> sources = ["- The repository source code, project files, build and package manifests, README files and configuration."];
        if (constitutionPath is not null)
        {
            sources.Add($"- SpecKit constitution: {constitutionPath}");
        }

        if (specsDirectory is not null)
        {
            sources.Add($"- SpecKit feature specs: {specsDirectory}");
        }

        return Headless(
            $"""
            Infer this project's details from the existing repository.

            Sources to read:
            {string.Join("\n", sources)}

            ARCH.md: languages, frameworks, project structure, architecture style and key design decisions.
            DISCOVERY.md: purpose, problems solved, actors, requirements, use cases and existing capabilities.
            MODEL.md: entities, relationships, persistence and constraints found in the code.
            GOV.md: security, compliance, operational, testing and release rules found in the repository.
            DESIGN.md: component design, when the repository shows one.
            Return THEME.md only when the application has a visual theme. Otherwise leave it out.
            """,
            checkout, currentFields, ["ARCH.md", "DISCOVERY.md", "THEME.md", "DESIGN.md", "MODEL.md", "GOV.md"]);
    }

    private static string Headless(string task, string checkout, string currentFields, IReadOnlyList<string> allowed) => $$"""
        {{task}}

        Repository: {{checkout}}
        Allowed files: {{string.Join(", ", allowed)}}

        The project's current fields:
        {{currentFields}}

        Rules:
        - Do not write files. DevCraft saves the project fields from your response.
        - Use the current field as the base. Keep its structure, operator decisions and anything you have no evidence to change.
        - Record only facts you found evidence for. Do not invent requirements, entities or decisions.
        - Return a file only when its content should change, and return its complete new content.

        Respond with only this JSON object and nothing else:
        {
          "success": true,
          "summary": "One or two sentences describing what changed.",
          "files": [ { "name": "GOV.md", "content": "complete Markdown content" } ],
          "projectConventions": "Markdown list of project facts, or null"
        }
        Use "success": false with a summary explaining why when you cannot complete the work.
        """;
}
