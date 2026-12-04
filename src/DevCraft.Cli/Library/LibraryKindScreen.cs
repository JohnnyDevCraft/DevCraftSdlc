using DevCraft.Cli.Menus;
using DevCraft.Cli.Navigation;
using DevCraft.Core.Api.Contracts;

namespace DevCraft.Cli.Library;

/// <summary>
/// One library kind: list, view, search (name and content, client side), create, edit and delete (TASK-063, R6.2).
/// The name is edited in an EditFields form and the content in EditText, both pre-filled when editing (TASK-106).
/// Service validation errors and in-use refusals are shown in the service's words. Skills also have Run.
/// </summary>
public sealed class LibraryKindScreen(CliSession session, LibraryKind kind, LibraryConversation conversation)
{
    public const string View = "View";
    public const string Edit = "Edit";
    public const string Delete = "Delete";
    public const string Run = "Run skill";
    public const string Back = "Back";

    private IConsoleInteraction Console => session.Console;

    public void Show()
    {
        string search = "";
        while (true)
        {
            var items = session.Call(ct => session.Client.GetLibraryItemsAsync(kind, ct));
            if (!items.IsSuccess)
            {
                session.Report(items);
                return;
            }

            List<LibraryItemView> all = items.Value ?? [];
            List<LibraryItemView> shown = LibrarySearch.Filter(all, search);
            NavigationResult choice = Console.NavigateList(new NavigationListOptions(
                LibraryKindText.Plural(kind) + (search.Length == 0 ? "" : $" matching \"{search}\""),
                shown.Select(i => new NavigationItem(i.Id.ToString(), Row(i))).ToList(),
                Notes(all.Count, shown.Count, search)));
            switch (choice.Intent)
            {
                case NavigationIntent.Back:
                    return;
                case NavigationIntent.New:
                    Save(null);
                    break;
                case NavigationIntent.Filter:
                    search = AskSearch(search);
                    break;
                case NavigationIntent.Open when shown.FirstOrDefault(i => i.Id.ToString() == choice.ItemId) is { } item:
                    Open(item);
                    break;
            }
        }
    }

    private List<string> Notes(int total, int shown, string search)
    {
        List<string> notes = [];
        if (LibraryKindText.Help(kind) is { } help)
        {
            notes.Add(help);
        }

        if (total == 0)
        {
            notes.Add($"No {LibraryKindText.Plural(kind).ToLowerInvariant()} yet. Press n to create one.");
        }
        else if (shown == 0)
        {
            notes.Add($"Nothing matches \"{search}\". Press / to change the search.");
        }

        return notes;
    }

    private static string Row(LibraryItemView item) =>
        item.Source is { Length: > 0 } source ? $"{item.Name} - {source}" : item.Name;

    private string AskSearch(string current)
    {
        FieldEditResult form = Console.EditFields(new FieldEditOptions($"Search {LibraryKindText.Plural(kind).ToLowerInvariant()}", [new FieldEditField("search", "Name or content contains", current)]));
        return form.Saved ? form.Values.GetValueOrDefault("search", "").Trim() : current;
    }

    private void Open(LibraryItemView item)
    {
        List<string> actions = kind == LibraryKind.Skills ? [View, Run, Edit, Delete, Back] : [View, Edit, Delete, Back];
        switch (Console.Select(item.Name, actions))
        {
            case View:
                ShowContent(item);
                break;
            case Run:
                new RunSkill(session, conversation).Run(item.Id);
                break;
            case Edit:
                Save(item);
                break;
            case Delete:
                if (session.Confirm($"Delete {item.Name}?"))
                {
                    session.Report(session.Call(ct => session.Client.DeleteLibraryItemAsync(kind, item.Id, ct)), $"Deleted {item.Name}.");
                }

                break;
        }
    }

    private void ShowContent(LibraryItemView item)
    {
        // The list may hold a stale copy; view what the service has now.
        var current = session.Call(ct => session.Client.GetLibraryItemAsync(kind, item.Id, ct));
        if (!current.IsSuccess)
        {
            session.Report(current);
            return;
        }

        Console.WriteStatus($"{current.Value!.Name} ({LibraryKindText.Singular(kind)})");
        Console.WriteStatus(current.Value.Content ?? "");
        Console.WaitForEnter("Press Enter to go back");
    }

    private void Save(LibraryItemView? item)
    {
        string singular = LibraryKindText.Singular(kind);
        FieldEditResult form = Console.EditFields(new FieldEditOptions(item is null ? $"New {singular}" : $"Edit {singular}",
            [new FieldEditField("name", "Name", item?.Name ?? "", Required: true)]));
        if (!form.Saved)
        {
            Console.WriteStatus("Cancelled; nothing was changed.");
            return;
        }

        string? content = item?.Content;
        if (item is not null)
        {
            var current = session.Call(ct => session.Client.GetLibraryItemAsync(kind, item.Id, ct));
            if (!current.IsSuccess)
            {
                session.Report(current);
                return;
            }

            content = current.Value!.Content;
        }

        TextEditResult text = Console.EditText(new TextEditOptions($"{form.Values.GetValueOrDefault("name", "")} content", content ?? ""));
        if (!text.Saved)
        {
            Console.WriteStatus("Cancelled; nothing was changed.");
            return;
        }

        // The service validates; its message is shown as it is.
        LibraryItemRequest request = new(form.Values.GetValueOrDefault("name", "").Trim(), text.Text);
        var result = item is null
            ? session.Call(ct => session.Client.CreateLibraryItemAsync(kind, request, ct))
            : session.Call(ct => session.Client.UpdateLibraryItemAsync(kind, item.Id, request, ct));
        session.Report(result, $"Saved {request.Name}.");
    }
}
