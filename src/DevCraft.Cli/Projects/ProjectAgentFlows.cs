using System.Text.Json;
using System.Text.Json.Nodes;
using DevCraft.Cli.Agents;
using DevCraft.Cli.Menus;
using DevCraft.Core.Configuration;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Projects;

/// <summary>
/// The legacy Project Management flows, adapted to the shared Project record (Beta 12 TASK-053, TASK-054, R4.11):
/// discovery, design, theme and setup run an interactive agent in the project's checkout with the AN-10 hand-back;
/// constitution import and Infer Project Details run the built-in agent headless and save only changed fields.
/// Nothing is written to <c>.devcraft</c>.
/// </summary>
public sealed class ProjectAgentFlows(CliSession session, ProjectFlowsFactory flows)
{
    public const string Discovery = "Project Discovery";
    public const string Design = "Project Design";
    public const string Theme = "Project Theme";
    public const string Setup = "Project Setup";
    public const string ImportConstitution = "Import SpecKit Constitution";
    public const string InferDetails = "Infer Project Details";
    public const string NotImported = "AGENT.md workflow state and working agreements were not imported; status and the active feature live on Features and Work Items, and the agreements are in DevCraft.md.";

    public static readonly IReadOnlyList<string> Actions = [Discovery, Design, Theme, Setup, ImportConstitution, InferDetails];

    private static readonly IReadOnlyList<string> ConstitutionAllowed = ["ARCH.md", "DISCOVERY.md", "THEME.md", "DESIGN.md", "MODEL.md", "GOV.md", "README.md"];
    private static readonly IReadOnlyList<string> InferAllowed = ["ARCH.md", "DISCOVERY.md", "THEME.md", "DESIGN.md", "MODEL.md", "GOV.md"];

    public void Run(string action, Project project)
    {
        if (flows.Create(session.Console) is not { } tools)
        {
            session.Console.WriteStatus("Agent flows are not available in this session.");
            return;
        }

        if (ProjectCheckout.Resolve(session, project) is not { } checkout)
        {
            return;
        }

        switch (action)
        {
            case Discovery:
                Interactive(tools, project, ProjectPrompts.DiscoveryTask, checkout);
                break;
            case Design:
                Interactive(tools, project, ProjectPrompts.DesignTask, checkout);
                break;
            case Theme:
                Interactive(tools, project, ProjectPrompts.ThemeTask, checkout);
                break;
            case Setup:
                Interactive(tools, project, ProjectPrompts.SetupTask, checkout);
                break;
            case ImportConstitution:
                Constitution(tools, project, checkout);
                break;
            case InferDetails:
                Infer(tools, project, checkout);
                break;
        }
    }

    private void Interactive(ProjectAgentTools tools, Project project, string task, string checkout)
    {
        if (ChooseAgent($"Which agent should work on {project.Name}?") is { } choice)
        {
            new InteractiveProjectSession(session, tools.Interactive).Run(choice, project.Id, task, checkout);
        }
    }

    private void Constitution(ProjectAgentTools tools, Project project, string checkout)
    {
        string constitution = SpecKitConstitutionRecord.PathFor(checkout);
        if (!File.Exists(constitution))
        {
            session.Console.WriteStatus($"No SpecKit constitution found at {SpecKitConstitutionRecord.RelativePath}.");
            return;
        }

        if (Current(project.Id) is not { } current)
        {
            return;
        }

        string md5 = SpecKitConstitutionRecord.ComputeMd5(constitution);
        string? recorded = ProjectDocumentMapping.RecordedMd5(current[ProjectFields.Governance.Key]?.GetValue<string>());
        string changeNote;
        if (recorded is null)
        {
            changeNote = "This is the first import of this constitution into DevCraft.";
        }
        else if (!recorded.Equals(md5, StringComparison.OrdinalIgnoreCase))
        {
            changeNote = $"The constitution has changed since the last import (previous MD5 {recorded}, current MD5 {md5}). Update the fields to reflect what changed.";
        }
        else if (session.Console.Select($"The SpecKit constitution has already been imported (MD5 {md5}). Import it again anyway?", ["No", "Yes"]) != "Yes")
        {
            session.Console.WriteStatus($"The SpecKit constitution is already imported and unchanged (MD5 {md5}). No agent was run.");
            return;
        }
        else
        {
            changeNote = "The constitution is unchanged since the last import. The operator asked to apply it again, so reconcile the fields with it.";
        }

        string prompt = ProjectPrompts.ConstitutionImport(checkout, constitution, changeNote, Fields(current));
        Headless(tools, project, checkout, prompt, "SpecKit constitution import", "Reading the SpecKit constitution", ConstitutionAllowed,
            ProjectDocumentMapping.ConstitutionSection(SpecKitConstitutionRecord.RelativePath, md5), NotImported);
    }

    private void Infer(ProjectAgentTools tools, Project project, string checkout)
    {
        if (Current(project.Id) is not { } current)
        {
            return;
        }

        string constitution = SpecKitConstitutionRecord.PathFor(checkout);
        string specs = Path.Combine(checkout, "specs");
        string prompt = ProjectPrompts.InferDetails(checkout, File.Exists(constitution) ? constitution : null, Directory.Exists(specs) ? specs : null, Fields(current));
        Headless(tools, project, checkout, prompt, "Infer Project Details", "Inferring project details", InferAllowed, null, null);
    }

    private void Headless(ProjectAgentTools tools, Project project, string checkout, string prompt, string label, string activity,
        IReadOnlyList<string> allowed, string? constitutionSection, string? closingNote)
    {
        var systems = session.Call(ct => session.Client.GetAgentSystemsAsync(ct));
        var settings = session.Call(ct => session.Client.GetSettingsAsync(ct));
        if (!systems.IsSuccess || !settings.IsSuccess)
        {
            session.Report(systems.IsSuccess ? settings : systems);
            return;
        }

        if (AgentChoice.BuiltIn(settings.Value ?? new AppConfig(), systems.Value ?? []) is not { } choice)
        {
            session.Console.WriteStatus("No active agent system is configured. Set one up under Agents > Agent Systems.");
            return;
        }

        HeadlessAgentResult result = session.Console.RunStatus($"{activity} with {choice.System.Name}...", () => tools.Headless.Run(choice, prompt, checkout));
        foreach (string path in result.ChangedPaths)
        {
            session.Console.WriteStatus($"Warning: the agent changed {path} although it was told not to; review it.");
        }

        if (!result.Ok || result.Json is not { } reply)
        {
            session.Console.WriteStatus($"{label} failed: {result.Error} Nothing was written.");
            return;
        }

        if (reply.ValueKind != JsonValueKind.Object || (reply.TryGetProperty("success", out JsonElement success) && success.ValueKind == JsonValueKind.False))
        {
            string why = reply.ValueKind == JsonValueKind.Object && reply.TryGetProperty("summary", out JsonElement s) ? s.GetString() ?? "" : "";
            session.Console.WriteStatus($"{label} failed: {why} Nothing was written.");
            return;
        }

        // Fresh read right before mapping, so standards and governance sections build on the stored text.
        if (Current(project.Id) is not { } current)
        {
            return;
        }

        var (values, ignored, summary) = ProjectDocumentMapping.Map(reply, current, allowed, constitutionSection);
        IReadOnlyList<string> written = values.Count == 0 ? [] : ProjectFieldSaver.Save(session, project.Id, values, "");
        List<string> parts = [$"{label} complete."];
        parts.Add(written.Count == 0
            ? "No project fields changed; they already match."
            : $"Updated {string.Join(", ", ProjectFields.Handback.Where(f => written.Contains(f.Key)).Select(f => f.Label))}.");
        if (ignored.Count > 0)
        {
            parts.Add($"Ignored files outside the allowed list: {string.Join(", ", ignored)}.");
        }

        if (summary.Length > 0)
        {
            parts.Add(summary);
        }

        if (closingNote is not null)
        {
            parts.Add(closingNote);
        }

        session.Console.WriteStatus(string.Join(' ', parts));
    }

    private AgentChoice? ChooseAgent(string title)
    {
        var systems = session.Call(ct => session.Client.GetAgentSystemsAsync(ct));
        var settings = session.Call(ct => session.Client.GetSettingsAsync(ct));
        if (!systems.IsSuccess || !settings.IsSuccess)
        {
            session.Report(systems.IsSuccess ? settings : systems);
            return null;
        }

        return new AgentSelectionPrompt(session.Console).Choose(systems.Value ?? [], settings.Value ?? new AppConfig(), title);
    }

    private JsonObject? Current(Guid projectId)
    {
        var current = session.Call(ct => session.Client.GetProjectJsonAsync(projectId, ct));
        if (!current.IsSuccess || current.Value is null)
        {
            session.Report(current);
            return null;
        }

        return current.Value;
    }

    private static string Fields(JsonObject project) => string.Join("\n\n", ProjectFields.Handback.Select(f =>
        $"### {f.HandbackFile}\n{(project[f.Key]?.GetValue<string>() is { Length: > 0 } text ? text : "(empty)")}"));
}
