using System.Text.Json.Nodes;
using DevCraft.Cli.Menus;
using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;
using DevCraft.Core.ServiceControl;

namespace DevCraft.Cli.Settings;

/// <summary>
/// Settings > Edit Settings (TASK-088 to TASK-090): one pre-filled EditFields form per UI group. Saving reads the
/// settings again just before the save, applies only the edited paths to that fresh copy and PUTs the whole object at
/// once (AN-08), so keys the CLI never shows and values the service wrote meanwhile survive. Restart fields are named.
/// </summary>
public sealed class SettingsEditor(CliSession session, Func<IServiceManager?> serviceManager)
{
    public const string Back = "Back";

    public void Run()
    {
        while (true)
        {
            string choice = session.Console.Select("Edit settings (saved to AppConfig.json by the service)", [.. SettingsGroups.All.Select(g => g.Title), Back]);
            SettingsGroup? group = SettingsGroups.All.FirstOrDefault(g => g.Title == choice);
            if (group is null)
            {
                return;
            }

            EditGroup(group);
        }
    }

    public SettingsSaveOutcome EditGroup(SettingsGroup group)
    {
        ApiResult<JsonObject> loaded = session.Call(ct => session.Client.GetSettingsJsonAsync(ct));
        if (!loaded.IsSuccess || loaded.Value is null)
        {
            session.Report(loaded);
            return SettingsSaveOutcome.None;
        }

        JsonObject opened = loaded.Value;
        group = WithLiveChoices(group, opened);
        Dictionary<string, string> shown = group.Fields.ToDictionary(f => f.Path, f => SettingsJson.Display(f, SettingsJson.Get(opened, f.Path)));
        ShowHints(group, opened);

        Dictionary<string, string> initial = new(shown);
        List<(SettingsField Field, JsonNode? Value)> edits;
        while (true)
        {
            FieldEditResult result = session.Console.EditFields(new FieldEditOptions(
                $"Settings - {group.Title}",
                [.. group.Fields.Select(f => new FieldEditField(f.Path, f.Label, initial[f.Path]))]));
            if (!result.Saved)
            {
                session.Console.WriteStatus("Settings were not changed.");
                return SettingsSaveOutcome.None;
            }

            List<string> errors = [];
            edits = [];
            foreach (SettingsField field in group.Fields)
            {
                string text = result.Values.TryGetValue(field.Path, out string? value) ? value : shown[field.Path];
                initial[field.Path] = text;
                if (text.Trim() == shown[field.Path].Trim())
                {
                    continue;
                }

                if (field.Kind == SettingsFieldKind.ConnectionString)
                {
                    string stored = SettingsJson.Get(opened, field.Path)?.GetValue<string>() ?? "";
                    string restored = ConnectionStringMask.Restore(text.Trim(), stored);
                    if (restored != stored)
                    {
                        edits.Add((field, JsonValue.Create(restored)));
                    }

                    continue;
                }

                if (SettingsJson.TryParse(field, text, out JsonNode? parsed) is { } error)
                {
                    errors.Add(error);
                    continue;
                }

                edits.Add((field, parsed));
            }

            if (errors.Count == 0)
            {
                break;
            }

            session.Console.WriteStatus(string.Join(Environment.NewLine, errors));
        }

        if (edits.Count == 0)
        {
            session.Console.WriteStatus("Settings were not changed.");
            return SettingsSaveOutcome.None;
        }

        return SaveAll(edits);
    }

    /// <summary>The automatic merge switch goes through its own call; the general save never changes it (WI-145 R2).</summary>
    private SettingsSaveOutcome SaveAll(IReadOnlyList<(SettingsField Field, JsonNode? Value)> edits)
    {
        List<(SettingsField Field, JsonNode? Value)> general = [.. edits.Where(e => e.Field.Path != SettingsGroups.AutoMergeEnabled)];
        SettingsSaveOutcome outcome = general.Count == 0 ? SettingsSaveOutcome.None : Save(general);
        if (general.Count == edits.Count || (general.Count > 0 && !outcome.Saved))
        {
            return outcome;
        }

        bool enabled = edits.Single(e => e.Field.Path == SettingsGroups.AutoMergeEnabled).Value!.GetValue<bool>();
        ApiResult<JsonObject> saved = session.Call(ct => session.Client.SetAutoMergeAsync(enabled, ct));
        session.Report(saved, $"The automatic merge master switch is {(enabled ? "on" : "off")}.");
        return saved.IsSuccess
            ? outcome with { Saved = true, EditedPaths = [.. outcome.EditedPaths, SettingsGroups.AutoMergeEnabled] }
            : outcome;
    }

    private SettingsSaveOutcome Save(IReadOnlyList<(SettingsField Field, JsonNode? Value)> edits)
    {
        // Read again right before the PUT: values the service wrote while the form was open (assist.lastAgent,
        // builtInAgents after a scan) must survive. Only the edited paths change on that fresh copy.
        ApiResult<JsonObject> fresh = session.Call(ct => session.Client.GetSettingsJsonAsync(ct));
        if (!fresh.IsSuccess || fresh.Value is null)
        {
            session.Report(fresh);
            return SettingsSaveOutcome.None;
        }

        List<SettingsField> restart = [.. edits.Select(e => e.Field).Where(f => f.NeedsRestart)];
        Func<IServiceManager?> manager = SettingsRestart.PinBeforeSave(restart, serviceManager);
        JsonObject settings = fresh.Value;
        foreach ((SettingsField field, JsonNode? value) in edits)
        {
            SettingsJson.Set(settings, field.Path, value);
        }

        ApiResult<SettingsSaveResponse> saved = session.Call(ct => session.Client.SaveSettingsAsync(settings, ct));
        if (!saved.IsSuccess)
        {
            session.Report(saved);
            return SettingsSaveOutcome.None;
        }

        session.Console.WriteStatus($"Settings saved: {string.Join(", ", edits.Select(e => SettingsRestart.Name(e.Field)))}.");
        SettingsRestart.Announce(session.Console, restart, manager);
        return new SettingsSaveOutcome(true, [.. edits.Select(e => e.Field.Path)], [.. restart.Select(f => f.Path)]);
    }

    /// <summary>
    /// The VS Code field becomes a choice of the installs the service finds now, plus empty (first install found) and the
    /// saved id, so an unchanged value stays valid (WI-143 R5.2, PR #16 review nit). Without a listing it stays free text
    /// and the service still refuses an install it cannot find.
    /// </summary>
    private SettingsGroup WithLiveChoices(SettingsGroup group, JsonObject settings)
    {
        if (!group.Fields.Any(f => f.Path == SettingsGroups.VsCode))
        {
            return group;
        }

        ApiResult<DevCraft.Core.Launching.EditorListing> editors = session.Call(ct => session.Client.GetEditorsAsync(ct));
        _editors = editors.Value;
        if (_editors is null)
        {
            return group;
        }

        string saved = SettingsJson.Get(settings, SettingsGroups.VsCode)?.GetValue<string>() ?? "";
        List<string> choices = ["", .. _editors.Items.Where(i => i.Available).Select(i => i.Id)];
        if (saved.Length > 0 && !choices.Contains(saved))
        {
            choices.Add(saved);
        }

        return group with
        {
            Fields = [.. group.Fields.Select(f => f.Path == SettingsGroups.VsCode ? f with { Kind = SettingsFieldKind.Choice, Choices = choices } : f)],
        };
    }

    private DevCraft.Core.Launching.EditorListing? _editors;

    /// <summary>Lists the active agent systems or the installed terminals above the forms that name them.</summary>
    private void ShowHints(SettingsGroup group, JsonObject settings)
    {
        if (group.Fields.Any(f => f.Path is SettingsGroups.BuiltInSystem or SettingsGroups.SummarySystem))
        {
            ApiResult<List<AgentSystem>> systems = session.Call(ct => session.Client.GetAgentSystemsAsync(ct));
            List<AgentSystem> active = [.. (systems.Value ?? []).Where(s => s.Active)];
            session.Console.WriteStatus(active.Count == 0
                ? "No active agent systems. Configure them under Agents > Agent Systems, or rescan agents from Settings."
                : "Active agent systems (models; thinking levels): " + string.Join(" | ", active.Select(s =>
                    $"{s.Name} ({string.Join(", ", s.Models.Where(m => m.Active).Select(m => m.Value))}; {string.Join(", ", s.ThinkingLevels.Where(t => t.Active).Select(t => t.Value))})")));
        }

        if (group.Fields.Any(f => f.Path == SettingsGroups.DefaultTerminal))
        {
            ApiResult<TerminalsResponse> terminals = session.Call(ct => session.Client.GetTerminalsAsync(ct));
            if (terminals.Value is { } found)
            {
                session.Console.WriteStatus($"Installed terminals: {string.Join(", ", found.Terminals.Where(t => t.Available).Select(TerminalLabel.For))}. Platform default: {found.Default ?? "(none)"}.");
            }
        }

        if (group.Fields.Any(f => f.Path == SettingsGroups.VsCode) && _editors is { } listing)
        {
            session.Console.WriteStatus(TerminalLabel.Editors(listing));
        }
    }
}
