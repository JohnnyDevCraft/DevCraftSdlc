namespace DevCraft.Cli.Settings;

/// <summary>How a browser sign-in started from the CLI (Trello, DevCraft Manager) ended.</summary>
public enum SignInOutcome
{
    /// <summary>The sign-in did not start (bad input, service refusal, or the operator backed out).</summary>
    NotStarted,

    Connected,

    TimedOut,

    Cancelled,

    /// <summary>The service reported that the sign-in failed; the screen has printed why.</summary>
    Failed,
}
