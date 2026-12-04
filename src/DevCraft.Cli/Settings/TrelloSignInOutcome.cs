namespace DevCraft.Cli.Settings;

/// <summary>How a Trello sign-in from the CLI ended.</summary>
public enum TrelloSignInOutcome
{
    /// <summary>The sign-in did not start (bad key, service refusal, or the operator backed out).</summary>
    NotStarted,

    Connected,

    TimedOut,

    Cancelled,
}
