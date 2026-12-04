using System.Text.Json;
using System.Text.Json.Nodes;
using DevCraft.Cli.Assist;
using DevCraft.Cli.Menus;
using DevCraft.Cli.Navigation;
using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.WorkItems;

/// <summary>
/// One Work Item: its details, then the actions the UI's detail page shows, under the same visibility rules (Beta 12
/// TASK-037, TASK-038, R3.7, R3.8). Linked Features open through <see cref="CliScreens.OpenFeature"/>.
/// </summary>
public sealed class WorkItemDetailScreen(CliSession session)
{
    public const string ActionsTitle = "Work Item actions";
    public const string DetailPrompt = "Press Enter for the Work Item actions";
    public const string MarkReady = "Mark Ready";
    public const string Edit = "Edit";
    public const string ManageLinks = "Manage Project links";
    public const string ImportFromTracker = "Import from tracker";
    public const string RerunInit = "Rerun Init";
    public const string InitInteractive = "Run Init interactively";
    public const string DismissError = "Dismiss last error";
    public const string OpenFeature = "Open a linked Feature";
    public const string ReleaseCopy = "Release a Feature's working copy";
    public const string Cancel = "Cancel Work Item";
    public const string Assist = AssistAction.Label;
    public const string Refresh = "Refresh";
    public const string Back = "Back";
    public const string NoProjects = "Link at least one Project before marking this Work Item Ready.";
    public const string CancelConfirmation = "Cancel this Work Item and all of its Features? Running agents are stopped.";
    public const string ImportStarted = "Import started. The Work Item updates when the import agent finishes.";
    public const string ReferenceKey = "reference";

    private static readonly WorkItemSystem[] TrackerSystems = [WorkItemSystem.ADO, WorkItemSystem.Jira, WorkItemSystem.Trello];

    public void Show(Guid id)
    {
        while (true)
        {
            var result = session.Call(ct => session.Client.GetWorkItemAsync(id, ct));
            if (!result.IsSuccess || result.Value is null)
            {
                session.Report(result);
                return;
            }

            var item = result.Value;
            session.Console.WriteStatus(string.Join(Environment.NewLine, WorkItemDetailText.Lines(item)));
            session.Console.WaitForEnter(DetailPrompt);

            var action = session.Console.Select(ActionsTitle, Actions(item));
            if (action == Back)
            {
                return;
            }

            Run(action, item, RawErrorAt(result));
        }
    }

    /// <summary>The actions the UI shows for this Work Item, in a stable order, ending with Refresh and Back.</summary>
    public static IReadOnlyList<string> Actions(WorkItemDetail w)
    {
        var closed = w.Status is WorkItemStatus.Complete or WorkItemStatus.Canceled;
        List<string> actions = [];
        if (w.Status == WorkItemStatus.Unapproved)
        {
            actions.Add(MarkReady);
        }

        actions.Add(Edit);
        actions.Add(ManageLinks);
        if (TrackerSystems.Contains(w.System))
        {
            actions.Add(ImportFromTracker);
        }

        if (w.WaitingForRepoGroup)
        {
            actions.Add(RerunInit);
        }

        if (w.InitFailure is not null && !w.InitRunning)
        {
            actions.Add(InitInteractive);
        }

        if (!string.IsNullOrWhiteSpace(w.LastError) && !w.LastErrorDismissed)
        {
            actions.Add(DismissError);
        }

        if (w.Features.Count > 0)
        {
            actions.Add(OpenFeature);
        }

        if (Releasable(w).Count > 0)
        {
            actions.Add(ReleaseCopy);
        }

        if (!closed)
        {
            actions.Add(Cancel);
        }

        actions.AddRange([Assist, Refresh, Back]);
        return actions;
    }

    private static List<WorkItemFeature> Releasable(WorkItemDetail w) =>
        w.Features.Where(f => !string.IsNullOrWhiteSpace(f.WorkingCopy) && !f.Running).ToList();

    private void Run(string action, WorkItemDetail item, string? rawErrorAt)
    {
        switch (action)
        {
            case MarkReady when item.Projects.Count == 0:
                session.Console.WriteStatus(NoProjects);
                break;
            case MarkReady:
                session.Report(session.Call(ct => session.Client.MarkWorkItemReadyAsync(item.Id, ct)), "Marked Ready.");
                break;
            case Edit:
                new WorkItemEditor(session).Edit(item.Id);
                break;
            case ManageLinks:
                new WorkItemLinksScreen(session).Manage(item.Id);
                break;
            case ImportFromTracker:
                Import(item);
                break;
            case RerunInit:
                session.Report(session.Call(ct => session.Client.RerunWorkItemInitAsync(item.Id, ct)), "WorkItem Init will run again.");
                break;
            case InitInteractive:
                session.Report(session.Call(ct => session.Client.StartWorkItemInitInteractiveAsync(item.Id, ct)),
                    "WorkItem Init opened in your default terminal; answer the agent there.");
                break;
            case DismissError:
                Dismiss(item, rawErrorAt);
                break;
            case OpenFeature:
                if (PickFeature("Linked Features", item, item.Features) is { } feature)
                {
                    session.Screens.OpenFeature(session, feature.Id);
                }

                break;
            case ReleaseCopy:
                if (PickFeature("Release a working copy", item, Releasable(item)) is { } releasable)
                {
                    Release(releasable);
                }

                break;
            case Cancel:
                if (session.Confirm(CancelConfirmation))
                {
                    session.Report(session.Call(ct => session.Client.CancelWorkItemAsync(item.Id, ct)), "Work Item canceled.");
                }

                break;
            case Assist:
                new AssistAction(session).Run(AssistTargetType.WorkItem, item.Id);
                break;
        }
    }

    /// <summary>The tracker reference, pre-filled with the external URL or ID, in a Terminal.Gui form (TASK-106).</summary>
    private void Import(WorkItemDetail item)
    {
        var edit = session.Console.EditFields(new FieldEditOptions($"Import from tracker{Environment.NewLine}Paste the {item.System} item's URL or ID.",
            [new FieldEditField(ReferenceKey, "URL or ID", item.ExternalUrl ?? item.ExternalId ?? "", Required: true)]));
        var reference = edit.Saved && edit.Values.TryGetValue(ReferenceKey, out var text) ? text.Trim() : "";
        if (reference.Length == 0)
        {
            return;
        }

        var result = session.Call(ct => session.Client.ImportWorkItemFromTrackerAsync(item.Id, reference, ct));
        session.Report(result, ImportStarted);
    }

    /// <summary>Sends back the <c>lastErrorAt</c> text exactly as the service wrote it; a newer error (409) just reloads.</summary>
    private void Dismiss(WorkItemDetail item, string? rawErrorAt)
    {
        var result = session.Call(ct => session.Client.DismissWorkItemErrorAsync(item.Id, rawErrorAt, ct));
        if (!result.IsSuccess && result.StatusCode != 409)
        {
            session.Console.WriteStatus($"Could not dismiss: {result.Message}");
        }
    }

    private WorkItemFeature? PickFeature(string title, WorkItemDetail item, IReadOnlyList<WorkItemFeature> features)
    {
        var choice = session.Console.NavigateList(new NavigationListOptions($"{title} - {item.TitleId} {item.Name}",
            features.Select(f => new NavigationItem(f.Id.ToString(), WorkItemDetailText.FeatureLine(item, f))).ToList(),
            null, "Arrows move, Space or Enter opens, Esc back"));
        return choice.Intent == NavigationIntent.Open ? features.FirstOrDefault(f => f.Id.ToString() == choice.ItemId) : null;
    }

    /// <summary>The UI's Release working copy: confirm, then on a refusal for a Feature with a branch offer Make safe and release.</summary>
    private void Release(WorkItemFeature feature)
    {
        if (!session.Confirm($"Release the working copy {feature.WorkingCopy} from \"{feature.Name}\"? No git command runs; the Feature gets a copy again when work resumes."))
        {
            return;
        }

        var result = session.Call(ct => session.Client.ReleaseFeatureCopyAsync(feature.Id, ct));
        if (result.Kind != ApiResultKind.Refused || result.StatusCode != 409 || feature.Branch is null)
        {
            session.Report(result, "Working copy released.");
            return;
        }

        var safe = session.Confirm(
            $"{result.Message}{Environment.NewLine}{Environment.NewLine}Make safe and release runs in the copy:{Environment.NewLine}" +
            $"git add -A{Environment.NewLine}git commit -m \"<Work Item> {feature.Name}: work in progress, released by DevCraft\"{Environment.NewLine}" +
            $"git push -u origin {feature.Branch}{Environment.NewLine}git switch <base branch>{Environment.NewLine}{Environment.NewLine}Then the copy is released.");
        if (safe)
        {
            session.Report(session.Call(ct => session.Client.MakeSafeReleaseFeatureCopyAsync(feature.Id, ct)), "Work saved and the working copy released.");
        }
    }

    private static string? RawErrorAt(ApiResult result)
    {
        try
        {
            return JsonNode.Parse(result.Body) is JsonObject json && json["lastErrorAt"] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
