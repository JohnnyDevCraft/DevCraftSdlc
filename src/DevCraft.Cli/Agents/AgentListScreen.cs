using DevCraft.Cli.Menus;
using DevCraft.Cli.Navigation;
using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Agents;

/// <summary>
/// Step agents or review agents: list, view, create, edit and delete with the UI's fields (Beta 12 TASK-059, R5.2).
/// A review agent sends <c>status:null, gated:false</c>; a step agent sends <c>active:null</c>, as the UI does.
/// </summary>
public sealed class AgentListScreen(CliSession session, AgentListKind kind)
{
    public const string DefaultLevel = "(default)";
    public const string AllProjects = "(all projects)";
    /// <summary>The choice beside the statuses that makes a Build & Test agent (WI-145 R32).</summary>
    public const string BuildTest = "Build & Test (local-only repositories, after the reviews)";

    public const string GatedTitle = "Gated (waits for Run under Gated automation)";

    /// <summary>Statuses a step agent can work on (UI <c>AGENT_STATUSES</c>).</summary>
    public static readonly IReadOnlyList<FeatureStatus> Statuses =
    [
        FeatureStatus.Discovery, FeatureStatus.Clarification, FeatureStatus.Research, FeatureStatus.Planning,
        FeatureStatus.Analysis, FeatureStatus.Implementation, FeatureStatus.Approval, FeatureStatus.Blocked,
    ];

    private bool Review => kind == AgentListKind.Review;

    private string Title => Review ? "Review agents" : "Step agents";

    private string Singular => Review ? "review agent" : "step agent";

    private IConsoleInteraction Console => session.Console;

    public void Run()
    {
        while (true)
        {
            var entries = session.Call(ct => session.Client.GetAgentsAsync(kind, ct));
            if (!entries.IsSuccess)
            {
                session.Report(entries);
                return;
            }

            List<AgentListEntry> list = entries.Value ?? [];
            List<string> notes = list.Count == 0 ? [$"No {Title.ToLowerInvariant()} yet. Press n to create one."] : [];
            NavigationResult choice = Console.NavigateList(new NavigationListOptions(Title, list.Select(e => new NavigationItem(e.Agent.Id.ToString(), Row(e.Agent))).ToList(), notes));
            switch (choice.Intent)
            {
                case NavigationIntent.Back:
                    return;
                case NavigationIntent.New:
                    Save(null);
                    break;
                case NavigationIntent.Open when list.FirstOrDefault(e => e.Agent.Id.ToString() == choice.ItemId) is { } entry:
                    Open(entry);
                    break;
            }
        }
    }

    private string Row(AgentView agent)
    {
        string flag = Review ? (agent.Active == true ? "active" : "inactive") : Builds(agent) ? "Build & Test" : $"{agent.Status}{(agent.Gated == true ? ", gated" : "")}";
        return $"{agent.Name} - {flag} - {agent.System} {agent.Model}{(agent.ThinkingLevel is null ? "" : " " + agent.ThinkingLevel)} - {agent.Project ?? "All projects"}";
    }

    private static bool Builds(AgentView? agent) => agent?.Role == AgentRole.BuildTest;

    private void Open(AgentListEntry entry)
    {
        AgentView agent = entry.Agent;
        Console.WriteStatus($"{agent.Name} ({Singular})");
        Console.WriteStatus($"System: {agent.System}; model: {agent.Model}; thinking level: {agent.ThinkingLevel ?? "default"}; project: {agent.Project ?? "All"}");
        Console.WriteStatus(Review ? $"Active: {(agent.Active == true ? "Yes" : "No")}" : Builds(agent) ? "Role: Build & Test" : $"Status: {agent.Status}; gated: {(agent.Gated == true ? "Yes" : "No")}");
        Console.WriteStatus($"Skills: {entry.Links?.SkillIds?.Count ?? 0}; governance: {entry.Links?.GovernanceIds?.Count ?? 0}");
        switch (Console.Select(agent.Name, ["Edit", "Delete", "Back"]))
        {
            case "Edit":
                Save(entry);
                break;
            case "Delete":
                if (!session.Confirm($"Delete {agent.Name}?"))
                {
                    return;
                }

                session.Report(session.Call(ct => session.Client.DeleteAgentAsync(kind, agent.Id, ct)), $"Deleted {agent.Name}.");
                break;
        }
    }

    private void Save(AgentListEntry? entry)
    {
        AgentView? current = entry?.Agent;
        var systems = session.Call(ct => session.Client.GetAgentSystemsAsync(ct));
        var projects = session.Call(ct => session.Client.GetProjectsAsync(ct));
        var skills = session.Call(ct => session.Client.GetLibraryItemsAsync(LibraryKind.Skills, ct));
        var governance = session.Call(ct => session.Client.GetLibraryItemsAsync(LibraryKind.Governance, ct));
        if (new ApiResult[] { systems, projects, skills, governance }.FirstOrDefault(r => !r.IsSuccess) is { } failed)
        {
            session.Report(failed);
            return;
        }

        List<AgentSystem> systemList = systems.Value ?? [];
        if (systemList.Count == 0)
        {
            Console.WriteStatus("No agent systems found. Rescan under Agents > Agent Systems first.");
            return;
        }

        FieldEditField nameField = new("name", "Name", current?.Name ?? "", Required: true);
        FieldEditResult form = Console.EditFields(new FieldEditOptions(current is null ? $"New {Singular}" : $"Edit {Singular}", [nameField]));
        string name = form.Values.GetValueOrDefault("name", "").Trim();
        if (!form.Saved)
        {
            Console.WriteStatus("Cancelled; nothing was changed.");
            return;
        }

        if (name.Length == 0)
        {
            Console.WriteStatus("A name is required.");
            return;
        }

        Guid defaultSystem = current?.SystemId ?? (systemList.FirstOrDefault(s => s.Active) ?? systemList[0]).Id;
        AgentSystem system = ChoicePicker.Pick(Console, "System",
            ChoicePicker.CurrentFirst(systemList.Select(s => (s.Active ? s.Name : $"{s.Name} (inactive)", s)), systemList.FirstOrDefault(s => s.Id == defaultSystem) ?? systemList[0]));

        if (system.Models.Count == 0)
        {
            Console.WriteStatus("Choose a model. Add one to the system first if the list is empty.");
            return;
        }

        // Models and thinking levels belong to a system, so switching system resets them (UI changeSystem).
        bool sameSystem = current?.SystemId == system.Id;
        Guid modelDefault = sameSystem ? current!.ModelId : (system.Models.FirstOrDefault(m => m.Active) ?? system.Models[0]).Id;
        Guid modelId = ChoicePicker.Pick(Console, $"Model for {system.Name}",
            ChoicePicker.CurrentFirst(system.Models.Select(m => (ModelLabel(m), m.Id)), modelDefault));

        Guid? levelDefault = sameSystem ? current!.ThinkingLevelId : null;
        Guid? levelId = ChoicePicker.Pick(Console, "Thinking level",
            ChoicePicker.CurrentFirst(new (string, Guid?)[] { (DefaultLevel, null) }.Concat(system.ThinkingLevels.Select(t => (LevelLabel(t), (Guid?)t.Id))), levelDefault));

        Guid? projectId = ChoicePicker.Pick(Console, "Project",
            ChoicePicker.CurrentFirst(new (string, Guid?)[] { (AllProjects, null) }.Concat((projects.Value ?? []).OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Select(p => (p.Name, (Guid?)p.Id))), current?.ProjectId));

        FeatureStatus? status = null;
        bool gated = false;
        bool? active = null;
        AgentRole? role = null;
        if (Review)
        {
            active = ChoicePicker.Pick(Console, "Active", ChoicePicker.CurrentFirst(new[] { ("Yes", true), ("No", false) }, current?.Active ?? true));
        }
        else
        {
            // No status means the Build & Test role; that agent works on no step, so it has no gate either.
            FeatureStatus? chosen = ChoicePicker.Pick(Console, "Status", ChoicePicker.CurrentFirst(
                Statuses.Select(s => (s.ToString(), (FeatureStatus?)s)).Append((BuildTest, null)), Builds(current) ? null : current?.Status ?? FeatureStatus.Discovery));
            role = chosen is null ? AgentRole.BuildTest : AgentRole.Step;
            status = chosen ?? FeatureStatus.Approval;
            gated = chosen is not null && ChoicePicker.Pick(Console, GatedTitle, ChoicePicker.CurrentFirst(new[] { ("No", false), ("Yes", true) }, current?.Gated ?? false));
        }

        TextEditResult prompt = Console.EditText(new TextEditOptions("Prompt", current?.PersonaPrompt ?? ""));
        if (!prompt.Saved)
        {
            Console.WriteStatus("Cancelled; nothing was changed.");
            return;
        }

        List<Guid> skillIds = Links("Skills", skills.Value ?? [], entry?.Links?.SkillIds, current is not null);
        List<Guid> governanceIds = Links("Governance", governance.Value ?? [], entry?.Links?.GovernanceIds, current is not null);

        AgentRequest request = new(name, system.Id, modelId, levelId, prompt.Text, projectId, status, gated, active, skillIds, governanceIds, role);
        var result = current is null
            ? session.Call(ct => session.Client.CreateAgentAsync(kind, request, ct))
            : session.Call(ct => session.Client.UpdateAgentAsync(kind, current.Id, request, ct));
        session.Report(result, $"Saved {name}.");
    }

    /// <summary>
    /// Skills or governance. The multi-select cannot pre-select, so an edit first offers to keep the current links.
    /// </summary>
    private List<Guid> Links(string title, List<LibraryItemView> items, List<Guid>? current, bool editing)
    {
        List<Guid> existing = current ?? [];
        if (editing && existing.Count > 0)
        {
            string names = string.Join(", ", items.Where(i => existing.Contains(i.Id)).Select(i => i.Name));
            if (Console.Select($"{title}: {names}", ["Keep", "Change"]) == "Keep")
            {
                return existing;
            }
        }

        return items.Count == 0 ? [] : ChoicePicker.PickMany(Console, title, items.Select(i => (i.Name, i.Id)).ToList());
    }

    private static string ModelLabel(AgentSystemModel model) =>
        AgentValueLabel.For(model.Name, model.Value) + (model.Active ? "" : " (inactive)");

    private static string LevelLabel(AgentThinkingLevel level) => AgentValueLabel.For(level.Name, level.Value);
}
