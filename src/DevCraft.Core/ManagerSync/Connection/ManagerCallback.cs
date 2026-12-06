namespace DevCraft.Core.ManagerSync.Connection;

/// <summary>The query of the sign-in callback: the state, and the code or Manager's OAuth error.</summary>
public sealed record ManagerCallback(string State, string? Code, string? Error)
{
    /// <summary>Never prints the code or the state.</summary>
    public override string ToString() => $"ManagerCallback {{ HasCode = {!string.IsNullOrEmpty(Code)}, Error = {Error} }}";
}
