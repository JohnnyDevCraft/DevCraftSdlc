namespace DevCraft.Cli.Menus;

/// <summary>
/// Screens one package opens from another (a Work Item's linked Feature, the imports under Settings). Each package
/// wires its own entry in <see cref="MainMenuSections.Wire"/>; until then the entry says it is not built yet.
/// </summary>
public sealed class CliScreens
{
    public Action<CliSession, Guid> OpenFeature { get; set; } = (session, _) => Unavailable(session);

    public Action<CliSession, Guid> OpenWorkItem { get; set; } = (session, _) => Unavailable(session);

    public Action<CliSession, Guid> OpenProject { get; set; } = (session, _) => Unavailable(session);

    /// <summary>Library > Import Existing Library (also under Settings, R8.5).</summary>
    public Action<CliSession> ImportLibraryFolder { get; set; } = Unavailable;

    /// <summary>Library > Import from URL (also under Settings, R8.5).</summary>
    public Action<CliSession> ImportLibraryUrl { get; set; } = Unavailable;

    /// <summary>Settings > Import Situational Awareness Logs (R7.9).</summary>
    public Action<CliSession> ImportSituationLogs { get; set; } = Unavailable;

    private static void Unavailable(CliSession session) => session.Console.WriteStatus(PlaceholderSection.Message);
}
