using System.Text.RegularExpressions;
using DevCraft.Cli.Menus;
using DevCraft.Cli.Navigation;
using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Watchers;

namespace DevCraft.Cli.Settings;

/// <summary>
/// Settings > Trello (TASK-094, R8.6): connect (prints the authorize URL, opens the browser, then polls the connection
/// every 2 seconds for up to 10 minutes, Esc cancels), and the watchers: list, add, remove and poll now.
/// </summary>
public sealed partial class TrelloScreen(CliSession session, IBrowserLauncher browser, TrelloSignInWait wait)
{
    public const string ConnectChoice = "Connect to Trello";
    public const string WatcherList = "Watchers";
    public const string AddWatcherChoice = "Add watcher";
    public const string PollNow = "Poll watchers now";
    public const string RemoveWatcher = "Remove watcher";
    public const string UseSavedKey = "Use the saved API key";
    public const string EnterNewKey = "Enter a different API key";
    public const string Back = "Back";

    /// <summary>The UI's Auto Ready warning, verbatim.</summary>
    public const string AutoReadyWarning =
        "When this is on, anyone who can add a card to the intake list can start agents with full access to this computer.";

    /// <summary>The UI's label note, verbatim.</summary>
    public const string LabelNote =
        "Each card needs a label named after a DevCraft Project; every matching label links that Project. A card with no matching label stays in the intake list and gets one comment from DevCraft.";

    public const string InvalidKey = "The Trello API key is 32 letters and digits.";
    public const string InvalidInterval = "The interval must be between 15 and 86400 seconds.";

    private const int MinInterval = 15;
    private const int MaxInterval = 86400;

    public static readonly IReadOnlyList<string> Choices = [ConnectChoice, WatcherList, AddWatcherChoice, PollNow, Back];

    public void Run()
    {
        while (true)
        {
            TrelloConnectionStatus? status = Status();
            string title = status switch
            {
                null => "Trello",
                { Connected: true } => $"Trello - connected as {status.Username ?? "(unknown)"}",
                { HasApiKey: true } => "Trello - not connected (an API key is saved)",
                _ => "Trello - not connected",
            };
            if (!string.IsNullOrWhiteSpace(status?.Error))
            {
                session.Console.WriteStatus($"Trello: {status.Error}");
            }

            switch (session.Console.Select(title, Choices))
            {
                case ConnectChoice:
                    Connect();
                    break;
                case WatcherList:
                    Watchers();
                    break;
                case AddWatcherChoice:
                    AddWatcher();
                    break;
                case PollNow:
                    Poll();
                    break;
                default:
                    return;
            }
        }
    }

    /// <summary>Starts the sign-in and waits for Trello to hand the connection back (or a new account, on reconnect).</summary>
    public TrelloSignInOutcome Connect()
    {
        ApiResult<TrelloConnectionStatus> current = session.Call(ct => session.Client.GetTrelloConnectionAsync(ct));
        if (!current.IsSuccess || current.Value is null)
        {
            session.Report(current);
            return TrelloSignInOutcome.NotStarted;
        }

        string? apiKey = null;
        bool enterKey = !current.Value.HasApiKey;
        if (!enterKey)
        {
            string choice = session.Console.Select("Trello API key", [UseSavedKey, EnterNewKey, Back]);
            if (choice == Back)
            {
                return TrelloSignInOutcome.NotStarted;
            }

            enterKey = choice == EnterNewKey;
        }

        if (enterKey)
        {
            FieldEditResult form = session.Console.EditFields(new FieldEditOptions(
                "Trello API key (from https://trello.com/power-ups/admin)",
                [new FieldEditField("apiKey", "API key (32 letters and digits)", "")]));
            if (!form.Saved)
            {
                return TrelloSignInOutcome.NotStarted;
            }

            apiKey = (form.Values.TryGetValue("apiKey", out string? entered) ? entered : "").Trim();
            if (!ApiKeyPattern().IsMatch(apiKey))
            {
                session.Console.WriteStatus(InvalidKey);
                return TrelloSignInOutcome.NotStarted;
            }
        }

        ApiResult<TrelloConnectResponse> started = session.Call(ct => session.Client.ConnectTrelloAsync(apiKey, ct));
        if (!started.IsSuccess || started.Value is null)
        {
            session.Report(started);
            return TrelloSignInOutcome.NotStarted;
        }

        string? previousUsername = current.Value.Connected ? current.Value.Username : null;
        string url = started.Value.AuthorizeUrl;
        session.Console.WriteStatus($"Open this page to let DevCraft use your Trello account: {url}");
        if (!browser.Open(url))
        {
            session.Console.WriteStatus("No browser could be opened; open the link above by hand.");
        }

        session.Console.WriteStatus("Waiting for the Trello sign-in (up to 10 minutes). Press Esc to cancel.");
        return WaitForSignIn(previousUsername);
    }

    /// <summary>Lists the watchers; open one to remove it, n adds one.</summary>
    public void Watchers()
    {
        while (true)
        {
            ApiResult<List<TrelloWatcherView>> loaded = session.Call(ct => session.Client.GetTrelloWatchersAsync(ct));
            if (!loaded.IsSuccess || loaded.Value is null)
            {
                session.Report(loaded);
                return;
            }

            List<TrelloWatcherView> watchers = loaded.Value;
            NavigationResult picked = session.Console.NavigateList(new NavigationListOptions(
                "Trello watchers",
                [.. watchers.Select(w => new NavigationItem(w.Id.ToString(), Describe(w)))],
                watchers.Count == 0 ? ["No Trello watchers yet. Press n to add one."] : null));
            switch (picked.Intent)
            {
                case NavigationIntent.Back:
                    return;
                case NavigationIntent.New:
                    AddWatcher();
                    continue;
                case NavigationIntent.Open:
                    TrelloWatcherView? watcher = watchers.FirstOrDefault(w => w.Id.ToString() == picked.ItemId);
                    if (watcher is not null)
                    {
                        Manage(watcher);
                    }

                    continue;
                default:
                    continue;
            }
        }
    }

    /// <summary>Board, intake list, imported list, then interval and Auto Ready (with the UI's warning).</summary>
    public void AddWatcher()
    {
        TrelloConnectionStatus? status = Status();
        if (status is not { Connected: true })
        {
            session.Console.WriteStatus($"Connect to Trello first (Settings > Trello > {ConnectChoice}).");
            return;
        }

        ApiResult<List<TrelloBoard>> boards = session.Call(ct => session.Client.GetTrelloBoardsAsync(ct));
        if (!boards.IsSuccess || boards.Value is null)
        {
            session.Report(boards);
            return;
        }

        if (boards.Value.Count == 0)
        {
            session.Console.WriteStatus("This Trello account has no boards.");
            return;
        }

        TrelloBoard board = Choose("Trello board - where the cards arrive", boards.Value, b => b.Id, b => b.Name);
        ApiResult<List<TrelloList>> lists = session.Call(ct => session.Client.GetTrelloListsAsync(board.Id, ct));
        if (!lists.IsSuccess || lists.Value is null)
        {
            session.Report(lists);
            return;
        }

        if (lists.Value.Count < 2)
        {
            session.Console.WriteStatus("The board needs two lists: one cards arrive in and one imported cards move to.");
            return;
        }

        TrelloList intake = Choose("Intake list - new cards here become Work Items", lists.Value, l => l.Id, l => l.Name);
        TrelloList imported = Choose("Imported list - cards move here once imported", [.. lists.Value.Where(l => l.Id != intake.Id)], l => l.Id, l => l.Name);

        session.Console.WriteStatus(LabelNote);
        if (Schedule() is not { } schedule)
        {
            session.Console.WriteStatus("Watcher not added.");
            return;
        }

        if (schedule.AutoReady)
        {
            session.Console.WriteStatus(AutoReadyWarning);
            if (!session.Confirm($"{AutoReadyWarning}{Environment.NewLine}Add this watcher with Auto Ready on?"))
            {
                session.Console.WriteStatus("Watcher not added.");
                return;
            }
        }

        ApiResult<TrelloWatcherView> created = session.Call(ct => session.Client.CreateTrelloWatcherAsync(
            new TrelloWatcherRequest(board.Id, intake.Id, imported.Id, schedule.Interval, schedule.AutoReady), ct));
        session.Report(created, "Trello watcher added.");
    }

    private void Poll()
    {
        ApiResult<List<TrelloWatcherView>> polled = session.Call(ct => session.Client.PollTrelloWatchersAsync(ct));
        if (!polled.IsSuccess || polled.Value is null)
        {
            session.Report(polled);
            return;
        }

        if (polled.Value.Count == 0)
        {
            session.Console.WriteStatus("No Trello watchers to poll.");
            return;
        }

        foreach (TrelloWatcherView watcher in polled.Value)
        {
            session.Console.WriteStatus(Describe(watcher));
        }
    }

    private void Manage(TrelloWatcherView watcher)
    {
        // Watchers are never edited (as in the UI): to change one, remove it and add it again.
        if (session.Console.Select(Describe(watcher), [RemoveWatcher, Back]) != RemoveWatcher)
        {
            return;
        }

        if (!session.Confirm($"Stop watching '{watcher.IntakeListName}' on '{watcher.BoardName}'? Cards already imported stay as Work Items."))
        {
            return;
        }

        ApiResult removed = session.Call(ct => session.Client.DeleteTrelloWatcherAsync(watcher.Id, ct));
        session.Report(removed, "Trello watcher removed.");
    }

    private TrelloSignInOutcome WaitForSignIn(string? previousUsername)
    {
        DateTimeOffset start = wait.Now();
        while (wait.Now() - start < TrelloSignInWait.Limit)
        {
            if (wait.CancelRequested())
            {
                session.Console.WriteStatus("Trello sign-in cancelled. Connect again to retry.");
                return TrelloSignInOutcome.Cancelled;
            }

            wait.Delay(TrelloSignInWait.PollInterval);
            ApiResult<TrelloConnectionStatus> polled = session.Call(ct => session.Client.GetTrelloConnectionAsync(ct));
            if (polled.Value is { Connected: true } status && (previousUsername is null || status.Username != previousUsername))
            {
                session.Console.WriteStatus($"Connected to Trello as {status.Username ?? "your account"}.");
                return TrelloSignInOutcome.Connected;
            }
        }

        session.Console.WriteStatus("Trello sign-in timed out. Connect again to retry.");
        return TrelloSignInOutcome.TimedOut;
    }

    private (int Interval, bool AutoReady)? Schedule()
    {
        string interval = "60";
        string autoReady = "no";
        while (true)
        {
            FieldEditResult form = session.Console.EditFields(new FieldEditOptions(
                "Trello watcher",
                [
                    new FieldEditField("intervalSeconds", "Interval (seconds, 15 to 86400)", interval),
                    new FieldEditField("autoReady", "Mark imported Work Items Ready (yes or no)", autoReady),
                ]));
            if (!form.Saved)
            {
                return null;
            }

            interval = form.Values.TryGetValue("intervalSeconds", out string? i) ? i.Trim() : interval;
            autoReady = form.Values.TryGetValue("autoReady", out string? a) ? a.Trim() : autoReady;
            List<string> errors = [];
            if (!int.TryParse(interval, out int seconds) || seconds is < MinInterval or > MaxInterval)
            {
                errors.Add(InvalidInterval);
            }

            bool? ready = autoReady.ToLowerInvariant() switch
            {
                "yes" or "y" or "true" => true,
                "no" or "n" or "false" or "" => false,
                _ => null,
            };
            if (ready is null)
            {
                errors.Add("Mark imported Work Items Ready must be yes or no.");
            }

            if (errors.Count == 0)
            {
                return (seconds, ready!.Value);
            }

            session.Console.WriteStatus(string.Join(Environment.NewLine, errors));
        }
    }

    private T Choose<T>(string title, IReadOnlyList<T> items, Func<T, string> id, Func<T, string> name)
    {
        // Names can repeat on Trello, so a repeated name carries its id.
        HashSet<string> repeated = [.. items.GroupBy(name).Where(g => g.Count() > 1).Select(g => g.Key)];
        List<string> labels = [.. items.Select(item => repeated.Contains(name(item)) ? $"{name(item)} ({id(item)})" : name(item))];
        string chosen = session.Console.Select(title, labels);
        int index = labels.IndexOf(chosen);
        return items[index < 0 ? 0 : index];
    }

    private TrelloConnectionStatus? Status()
    {
        ApiResult<TrelloConnectionStatus> status = session.Call(ct => session.Client.GetTrelloConnectionAsync(ct));
        if (!status.IsSuccess)
        {
            session.Report(status);
        }

        return status.Value;
    }

    private static string Describe(TrelloWatcherView w)
    {
        string text = $"{w.BoardName}: {w.IntakeListName} -> {w.ImportedListName} · every {w.IntervalSeconds} s · Auto Ready {(w.AutoReady ? "Yes" : "No")}"
            + $" · last run {(w.LastRun is { } run ? run.ToLocalTime().ToString("g") : "never")} · imported last/total {w.LastImported} / {w.TotalImported}";
        if (!string.IsNullOrWhiteSpace(w.LastError))
        {
            text += $" · error: {w.LastError}";
        }

        if (w.FailedCards > 0)
        {
            text += $" · {w.FailedCards} {(w.FailedCards == 1 ? "card needs" : "cards need")} a label named after a Project.";
        }

        return text;
    }

    [GeneratedRegex("^[A-Za-z0-9]{32}$")]
    private static partial Regex ApiKeyPattern();
}
