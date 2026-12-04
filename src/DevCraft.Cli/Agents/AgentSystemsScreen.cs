using DevCraft.Cli.Menus;
using DevCraft.Cli.Navigation;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Agents;

/// <summary>
/// Agent Systems: rescan, view, configure (<c>PUT /api/agent-systems/{id}</c>, including Active, which the UI does not
/// offer), add a model and add a thinking level (Beta 12 TASK-060, R5.3).
/// </summary>
public sealed class AgentSystemsScreen(CliSession session)
{
    public const string View = "View and configure systems";
    public const string Rescan = "Rescan agent systems";
    public const string Back = "Back";

    private IConsoleInteraction Console => session.Console;

    public void Run()
    {
        while (true)
        {
            switch (Console.Select("Agent Systems", [View, Rescan, Back]))
            {
                case View:
                    Browse();
                    break;
                case Rescan:
                    RunRescan();
                    break;
                default:
                    return;
            }
        }
    }

    private void RunRescan()
    {
        var scan = Console.RunStatus("Scanning this machine for agent systems...", () => session.Call(ct => session.Client.ScanAgentSystemsAsync(ct)));
        if (!scan.IsSuccess)
        {
            session.Report(scan);
            return;
        }

        string found = scan.Value?.Found is { Count: > 0 } f ? string.Join(", ", f) : "none";
        string missing = scan.Value?.Missing is { Count: > 0 } m ? string.Join(", ", m) : "none";
        Console.WriteStatus($"Agent systems rescanned. Found: {found}. Missing: {missing}.");
        var systems = session.Call(ct => session.Client.GetAgentSystemsAsync(ct));
        if (!systems.IsSuccess)
        {
            session.Report(systems);
            return;
        }

        foreach (AgentSystem system in systems.Value ?? [])
        {
            Console.WriteStatus(Row(system));
        }
    }

    private void Browse()
    {
        while (true)
        {
            var systems = session.Call(ct => session.Client.GetAgentSystemsAsync(ct));
            if (!systems.IsSuccess)
            {
                session.Report(systems);
                return;
            }

            List<AgentSystem> list = systems.Value ?? [];
            List<string> notes = list.Count == 0 ? ["No agent systems found. Choose Rescan agent systems to scan this machine."] : [];
            NavigationResult choice = Console.NavigateList(new NavigationListOptions("Agent systems",
                list.Select(s => new NavigationItem(s.Id.ToString(), Row(s))).ToList(), notes, "Arrows move, Space or Enter opens, r refreshes, Esc back"));
            switch (choice.Intent)
            {
                case NavigationIntent.Back:
                    return;
                case NavigationIntent.Open when list.FirstOrDefault(s => s.Id.ToString() == choice.ItemId) is { } system:
                    Open(system);
                    break;
            }
        }
    }

    private void Open(AgentSystem system)
    {
        Console.WriteStatus(Row(system));
        Console.WriteStatus($"Command: {system.Executable} {system.Arguments}");
        Console.WriteStatus($"Interactive: {system.Executable} {(string.IsNullOrWhiteSpace(system.InteractiveArguments) ? "(default)" : system.InteractiveArguments)}");
        Console.WriteStatus($"Model argument: {Shown(system.ModelArg)}; thinking level argument: {Shown(system.ThinkingLevelArg)}");
        Console.WriteStatus($"Models: {Values(system.Models.Select(m => (m.Name, m.Value, m.Active)))}");
        Console.WriteStatus($"Thinking levels: {Values(system.ThinkingLevels.Select(t => (t.Name, t.Value, t.Active)))}");
        switch (Console.Select(system.Name, ["Configure", "Add model", "Add thinking level", Back]))
        {
            case "Configure":
                Configure(system);
                break;
            case "Add model":
                AddValue(system, model: true);
                break;
            case "Add thinking level":
                AddValue(system, model: false);
                break;
        }
    }

    private void Configure(AgentSystem system)
    {
        FieldEditResult form = Console.EditFields(new FieldEditOptions($"Configure {system.Name}",
        [
            new FieldEditField("name", "Name", system.Name, Required: true),
            new FieldEditField("executable", "Executable", system.Executable, Required: true),
            new FieldEditField("arguments", "Arguments (headless runs)", system.Arguments),
            new FieldEditField("interactiveArguments", "Interactive arguments (empty: the default)", system.InteractiveArguments),
            new FieldEditField("modelArg", "Model argument", system.ModelArg),
            new FieldEditField("thinkingLevelArg", "Thinking level argument", system.ThinkingLevelArg),
        ]));
        if (!form.Saved)
        {
            Console.WriteStatus("Cancelled; nothing was changed.");
            return;
        }

        string Value(string key) => form.Values.GetValueOrDefault(key, "").Trim();
        if (Value("name").Length == 0 || Value("executable").Length == 0)
        {
            Console.WriteStatus("Name and executable are required.");
            return;
        }

        bool active = ChoicePicker.Pick(Console, "Active", ChoicePicker.CurrentFirst(new[] { ("Yes", true), ("No", false) }, system.Active));
        AgentSystemUpdateRequest request = new(Value("name"), Value("executable"), Value("arguments"), Value("interactiveArguments"),
            Value("modelArg"), Value("thinkingLevelArg"), active);
        session.Report(session.Call(ct => session.Client.UpdateAgentSystemAsync(system.Id, request, ct)), $"Saved {request.Name}.");
    }

    /// <summary>The UI's two prompts in one form: the value passed to the system (required) and an optional display name.</summary>
    private void AddValue(AgentSystem system, bool model)
    {
        string label = model ? "model" : "thinking level";
        FieldEditResult form = Console.EditFields(new FieldEditOptions($"Add {label}",
        [
            new FieldEditField("value", $"The {label} value passed to {system.Name} (for example \"opus\" or \"high\")", Required: true),
            new FieldEditField("name", "Display name (optional)"),
        ]));
        string value = form.Values.GetValueOrDefault("value", "").Trim();
        if (!form.Saved || value.Length == 0)
        {
            Console.WriteStatus(form.Saved ? "A value is required." : "Cancelled; nothing was changed.");
            return;
        }

        string name = form.Values.GetValueOrDefault("name", "").Trim();
        AgentSystemValueRequest request = new(name.Length == 0 ? null : name, value);
        var result = model
            ? session.Call(ct => session.Client.AddAgentSystemModelAsync(system.Id, request, ct))
            : session.Call(ct => session.Client.AddAgentSystemLevelAsync(system.Id, request, ct));
        session.Report(result, $"Added {label} {value} to {system.Name}.");
    }

    private static string Row(AgentSystem system) =>
        $"{system.Name}{(string.IsNullOrWhiteSpace(system.Version) ? "" : " " + system.Version)} ({(system.Active ? "Active" : "Inactive")})";

    private static string Shown(string value) => string.IsNullOrWhiteSpace(value) ? "(none)" : value;

    private static string Values(IEnumerable<(string Name, string Value, bool Active)> values)
    {
        List<string> list = values.Select(v => (v.Name == v.Value || string.IsNullOrWhiteSpace(v.Name) ? v.Value : $"{v.Value} ({v.Name})") + (v.Active ? "" : " [inactive]")).ToList();
        return list.Count == 0 ? "(none)" : string.Join(", ", list);
    }
}
