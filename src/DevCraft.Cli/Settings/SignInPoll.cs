namespace DevCraft.Cli.Settings;

/// <summary>What one look at the service says about a sign-in in progress (<see cref="SignInWait.PollUntil"/>).</summary>
public enum SignInPoll
{
    Pending,

    Connected,

    Failed,
}
