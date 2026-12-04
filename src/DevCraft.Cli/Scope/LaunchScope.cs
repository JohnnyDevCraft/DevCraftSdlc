namespace DevCraft.Cli.Scope;

/// <summary>
/// The Project the CLI was launched in, or global scope. Scope filters what Board, Projects and Work Items show; it is
/// not access control (Beta 12 R1.5).
/// </summary>
public sealed record LaunchScope(Guid? ProjectId, string? ProjectName)
{
    public static readonly LaunchScope Global = new(null, null);

    public bool IsGlobal => ProjectId is null;

    public string Label => IsGlobal ? "Scope: Global" : $"Scope: {ProjectName}";
}
