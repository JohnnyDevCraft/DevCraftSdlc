namespace DevCraft.Core.Automation;

/// <summary>Why a pull request could not be read (WI-145 R13). Every one means "wait", never "fine".</summary>
public enum PullRequestReadFailure
{
    NotSignedIn,
    NotFound,
    RateLimited,
    TimedOut,
    Unreadable,
}
