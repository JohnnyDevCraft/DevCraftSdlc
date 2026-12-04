using DevCraft.Cli.Menus;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

namespace DevCraft.Cli.WorkItems;

/// <summary>
/// Create and edit a Work Item with pre-filled Terminal.Gui forms: name, external ID and URL in one form, system and
/// automation as choices, then the long text fields in the text editor. Create in project scope links that Project and
/// lets the operator add more; edit never sends the Project list, so no link is replaced (Beta 12 TASK-035, R3.4 to
/// R3.6, AN-02, TASK-106).
/// </summary>
public sealed class WorkItemEditor(CliSession session)
{
    public const string NameKey = "name";
    public const string ExternalIdKey = "externalId";
    public const string ExternalUrlKey = "externalUrl";
    public const string SystemTitle = "System";
    public const string AutomationTitle = "Automation";
    public const string LongTextTitle = "Description, repro steps and acceptance criteria";
    public const string Save = "Save";
    public const string EditDescription = "Edit description";
    public const string EditRepoSteps = "Edit repro steps";
    public const string EditAcceptanceCriteria = "Edit acceptance criteria";
    public const string Cancel = "Cancel";
    public const string ProjectsTitle = "Projects to link as Writes (optional; change them later under Manage Project links)";
    public const string NameRequired = "A name is required.";

    public static string MoreProjectsTitle(string? scopeProject) =>
        $"{scopeProject} is linked as Writes. Link more Projects (optional)";

    /// <summary>Creates a Work Item; returns its id, or null when cancelled or refused.</summary>
    public Guid? Create()
    {
        // Projects are read before the form, so a failed read never discards what the operator typed.
        if (LoadProjects() is not { } projects || Collect("Create Work Item", WorkItemDraft.Empty) is not { } draft)
        {
            return null;
        }

        var links = ChooseProjects(projects);

        var result = session.Call(ct => session.Client.CreateWorkItemAsync(draft.ToRequest(links), ct));
        session.Report(result, $"Created {result.Value?.TitleId} {result.Value?.Name}.");
        return result.IsSuccess ? result.Value?.Id : null;
    }

    /// <summary>Edits a Work Item's fields; returns whether it was saved.</summary>
    public bool Edit(Guid id)
    {
        var detail = session.Call(ct => session.Client.GetWorkItemAsync(id, ct));
        if (!detail.IsSuccess || detail.Value is null)
        {
            session.Report(detail);
            return false;
        }

        if (Collect($"Edit {detail.Value.TitleId}", WorkItemDraft.From(detail.Value)) is not { } draft)
        {
            return false;
        }

        var result = session.Call(ct => session.Client.UpdateWorkItemAsync(id, draft.ToRequest(null), ct));
        session.Report(result, "Work Item saved.");
        return result.IsSuccess;
    }

    private WorkItemDraft? Collect(string title, WorkItemDraft start)
    {
        if (EditShortFields(title, start) is not { } draft)
        {
            return null;
        }

        draft = draft with
        {
            System = Choose(SystemTitle, draft.System),
            Automation = Choose(AutomationTitle, draft.Automation),
        };
        return EditLongFields(draft);
    }

    /// <summary>Name, external ID and URL; a missing name or a bad URL reopens the form with the entered values kept.</summary>
    private WorkItemDraft? EditShortFields(string title, WorkItemDraft draft)
    {
        var heading = title;
        while (true)
        {
            var result = session.Console.EditFields(new FieldEditOptions(heading,
            [
                new FieldEditField(NameKey, "Name", draft.Name, Required: true),
                new FieldEditField(ExternalIdKey, "External ID", draft.ExternalId),
                new FieldEditField(ExternalUrlKey, "External URL", draft.ExternalUrl),
            ]));
            if (!result.Saved)
            {
                return null;
            }

            string Value(string key, string fallback) => result.Values.TryGetValue(key, out var value) ? value.Trim() : fallback;
            draft = draft with
            {
                Name = Value(NameKey, draft.Name),
                ExternalId = Value(ExternalIdKey, draft.ExternalId),
                ExternalUrl = Value(ExternalUrlKey, draft.ExternalUrl),
            };

            string? problem = draft.Name.Length == 0 ? NameRequired
                : draft.ExternalUrl.Length > 0 && !WorkItemUrl.IsValid(draft.ExternalUrl) ? WorkItemUrl.InvalidMessage
                : null;
            if (problem is null)
            {
                return draft;
            }

            heading = $"{problem}{Environment.NewLine}{Environment.NewLine}{title}";
        }
    }

    /// <summary>The current value is offered first, so accepting the first choice keeps it.</summary>
    private T Choose<T>(string title, T current)
        where T : struct, Enum
    {
        var names = Enum.GetNames<T>();
        var answer = session.Console.Select(title, [current.ToString(), .. names.Where(n => n != current.ToString())]);
        return Enum.Parse<T>(answer);
    }

    private WorkItemDraft? EditLongFields(WorkItemDraft draft)
    {
        while (true)
        {
            switch (session.Console.Select(LongTextTitle, [Save, EditDescription, EditRepoSteps, EditAcceptanceCriteria, Cancel]))
            {
                case Save:
                    return draft;
                case EditDescription:
                    draft = draft with { Description = EditText("Description", draft.Description) };
                    break;
                case EditRepoSteps:
                    draft = draft with { RepoSteps = EditText("Repro steps", draft.RepoSteps) };
                    break;
                case EditAcceptanceCriteria:
                    draft = draft with { AcceptanceCriteria = EditText("Acceptance criteria", draft.AcceptanceCriteria) };
                    break;
                default:
                    session.Console.WriteStatus("Cancelled; nothing was saved.");
                    return null;
            }
        }
    }

    private string EditText(string title, string text)
    {
        var result = session.Console.EditText(new TextEditOptions(title, text));
        return result.Saved ? result.Text : text;
    }

    /// <summary>Every Project, or null (reported) when they cannot be read.</summary>
    private IReadOnlyList<Project>? LoadProjects()
    {
        var projects = session.Call(ct => session.Client.GetProjectsAsync(ct));
        if (!projects.IsSuccess)
        {
            session.Report(projects);
            return null;
        }

        return projects.Value ?? [];
    }

    /// <summary>The initial Project list: the scope Project, plus any the operator adds.</summary>
    private List<ProjectLinkRequest> ChooseProjects(IReadOnlyList<Project> projects)
    {
        List<ProjectLinkRequest> links = [];
        if (session.Scope.ProjectId is { } scoped)
        {
            links.Add(new ProjectLinkRequest(scoped, true));
        }

        var available = projects.Where(p => p.Id != session.Scope.ProjectId).OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
        if (available.Count == 0)
        {
            return links;
        }

        var labels = ProjectLabels(available);
        var chosen = session.Console.SelectMany(session.Scope.IsGlobal ? ProjectsTitle : MoreProjectsTitle(session.Scope.ProjectName), labels.Keys.ToList());
        links.AddRange(chosen.Where(labels.ContainsKey).Select(label => new ProjectLinkRequest(labels[label], true)));
        return links;
    }

    /// <summary>Project names as choices; a repeated name gets its short id so every label stays unique.</summary>
    internal static Dictionary<string, Guid> ProjectLabels(IReadOnlyList<Project> projects)
    {
        var repeated = projects.GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return projects.ToDictionary(p => repeated.Contains(p.Name) ? $"{p.Name} ({p.Id.ToString()[..8]})" : p.Name, p => p.Id);
    }
}
