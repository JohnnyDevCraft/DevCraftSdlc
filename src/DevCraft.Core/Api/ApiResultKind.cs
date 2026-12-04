namespace DevCraft.Core.Api;

/// <summary>Every outcome a DevCraft API call can have, as the CLI acts on it (Beta 12 TASK-005).</summary>
public enum ApiResultKind
{
    Ok,
    OkWithNote,
    NeedsConfirmation,
    Refused,
    BadInput,
    NotFound,
    Unauthorized,
    Unreachable,
    LaunchFailed,

    /// <summary>The service asked for confirmation and the operator said no; nothing was changed.</summary>
    Declined,
}
