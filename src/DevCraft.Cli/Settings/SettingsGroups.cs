namespace DevCraft.Cli.Settings;

/// <summary>
/// The settings the CLI edits (R8.1), grouped like the UI's settings form (<c>features/settings/settings.component.ts</c>).
/// Restart flags follow Research Topic 11 and AN-09: data folder, port, database, automation limits, loop interval,
/// shell, base branch, branch template and the built-in agent need a restart; the rest apply live.
/// </summary>
public static class SettingsGroups
{
    public const string DataFolder = "dataFolder";
    public const string ApiPort = "api.port";
    public const string ConnectionString = "database.connectionString";
    public const string BuiltInSystem = "builtInAgents.system";
    public const string SummarySystem = "situation.summaryAgent.system";
    public const string DefaultTerminal = "terminal.default";
    public const string VsCode = "editor.vsCode.id";
    public const string AnnounceEnabled = "announce.enabled";
    public const string AutoMergeEnabled = "automation.autoMergeEnabled";

    public static readonly IReadOnlyList<SettingsGroup> All =
    [
        new("General",
        [
            new(DataFolder, "Data folder (empty: ~/.DevCraft/data)", NeedsRestart: true),
            new(ApiPort, "API port", SettingsFieldKind.Integer, NeedsRestart: true, Minimum: 1, Maximum: 65535),
            new("featureTypes", "Feature types (comma separated)", SettingsFieldKind.List),
        ]),
        new("Database",
        [
            new("database.provider", "Database provider (Sqlite, SqlServer or MySql)", SettingsFieldKind.Choice, NeedsRestart: true, Choices: ["Sqlite", "SqlServer", "MySql"]),
            new(ConnectionString, "Database connection string (empty: devcraft.db in the data folder)", SettingsFieldKind.ConnectionString, NeedsRestart: true),
        ]),
        new("Automation",
        [
            new("automation.maxConcurrentAgents", "Max concurrent agents", SettingsFieldKind.Integer, NeedsRestart: true, Minimum: 1),
            new("automation.agentTimeoutMinutes", "Agent timeout (minutes; bounds every managed Feature run and every unattended run)", SettingsFieldKind.Integer, NeedsRestart: true, Minimum: 1),
            new("automation.maxBlockResolutionAttempts", "Max block resolution attempts (0: never automatically; Run or Unblock allows another)", SettingsFieldKind.Integer, NeedsRestart: true, Minimum: 0),
            new("automation.loopIntervalSeconds", "Loop interval (seconds)", SettingsFieldKind.Integer, NeedsRestart: true, Minimum: 5),
            // Applies live and is saved by its own call, never by the general save (WI-145 R2).
            new(AutoMergeEnabled, "Automatic merge master switch (yes or no; each Project also has its own)", SettingsFieldKind.YesNo),
        ]),
        new("WorkItem Init agent",
        [
            new(BuiltInSystem, "WorkItem Init agent system", NeedsRestart: true),
            new("builtInAgents.model", "WorkItem Init agent model", NeedsRestart: true),
            new("builtInAgents.thinkingLevel", "WorkItem Init agent thinking level (empty: default)", NeedsRestart: true),
        ]),
        new("Summary agent",
        [
            new(SummarySystem, "Summary agent system (empty: the WorkItem Init agent)"),
            new("situation.summaryAgent.model", "Summary agent model"),
            new("situation.summaryAgent.thinkingLevel", "Summary agent thinking level (empty: default)"),
        ]),
        new("Git",
        [
            new("git.branchTemplate", "Branch template, for example {user}/{type}/{ticket}-{description}", NeedsRestart: true),
            new("git.baseBranch", "Base branch (empty: repository default)", NeedsRestart: true),
            new("git.branchVariables", "Branch variables (key=value; key=value)", SettingsFieldKind.Map),
        ]),
        new("Shell & situation",
        [
            new(DefaultTerminal, "Default terminal (empty: platform default)"),
            // Applies live, like the terminal (WI-143 D11); the service refuses an install it cannot find now.
            new(VsCode, "Open in VS Code install id (empty: first install found)"),
            new("shell.executable", "Shell executable (empty: $SHELL)", NeedsRestart: true),
            new("situation.scale", "Situation scale (weeks or sprint)", SettingsFieldKind.Choice, Choices: ["weeks", "sprint"]),
            new("situation.enabled", "Situational awareness enabled (yes or no)", SettingsFieldKind.YesNo),
        ]),
        new("DevCraft Announce",
        [
            // Applies live: the service turns speech on or off without a restart (WI-140 R9.1).
            new(AnnounceEnabled, "Speak status changes (yes or no)", SettingsFieldKind.YesNo),
        ]),
    ];

    /// <summary>The group holding the setting at <paramref name="path"/>.</summary>
    public static SettingsGroup Containing(string path) =>
        All.First(group => group.Fields.Any(field => field.Path == path));
}
