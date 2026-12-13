namespace DevCraft.Core.Configuration;

public enum DbProvider
{
    Sqlite,
    SqlServer,
    MySql,
}

/// <summary>
/// Settings stored in <c>AppConfig.json</c> beside the binary (RT-3). Holds the Version 1 profile settings and the
/// Version 2 runtime settings.
/// </summary>
public class AppConfig
{
    /// <summary>Folder for the SQLite database, images, prompts and the API token. Empty means the default.</summary>
    public string DataFolder { get; set; } = "";

    public DatabaseSettings Database { get; set; } = new();
    public ApiSettings Api { get; set; } = new();
    public AutomationSettings Automation { get; set; } = new();
    public BuiltInAgentSettings BuiltInAgents { get; set; } = new();
    public GitSettings Git { get; set; } = new();
    public ShellSettings Shell { get; set; } = new();
    public SituationSettings Situation { get; set; } = new();
    public LoggingSettings Logging { get; set; } = new();
    public TerminalSettings Terminal { get; set; } = new();
    public AssistSettings Assist { get; set; } = new();
    public AnnounceSettings Announce { get; set; } = new();
    public EditorSettings Editor { get; set; } = new();

    /// <summary>Trello lists the service watches for new cards (WI-13).</summary>

    public List<string> FeatureTypes { get; set; } = ["enabler", "bug", "story"];
}

public class DatabaseSettings
{
    public DbProvider Provider { get; set; } = DbProvider.Sqlite;

    /// <summary>Empty for SQLite means <c>devcraft.db</c> in the data folder.</summary>
    public string ConnectionString { get; set; } = "";
}

public class ApiSettings
{
    public int Port { get; set; } = 5517;
}

public class AutomationSettings
{
    public int MaxConcurrentAgents { get; set; } = 2;
    public int AgentTimeoutMinutes { get; set; } = 60;

    /// <summary>
    /// Automatic block resolution attempts per Feature and original stage before DevCraft stops and asks the operator
    /// (WI-133 R5.2). 0 means no resolver starts automatically.
    /// </summary>
    public int MaxBlockResolutionAttempts { get; set; } = 2;

    public int LoopIntervalSeconds { get; set; } = 60;

    /// <summary>How long a stopping agent session gets to end by itself before DevCraft forces it (Spec R4.2).</summary>
    public int StopGraceSeconds { get; set; } = 10;

    /// <summary>
    /// DevCraft may merge finished Features of the Projects whose own switch is on (WI-145 R2). Off by default; only
    /// <c>PUT /api/settings/auto-merge</c> changes it, and it applies without a restart.
    /// </summary>
    public bool AutoMergeEnabled { get; set; }
}

/// <summary>System, model and thinking level used by Work Init and the tracker import (AG-7).</summary>
public class BuiltInAgentSettings
{
    public string System { get; set; } = "";
    public string Model { get; set; } = "";
    public string ThinkingLevel { get; set; } = "";
}

public class GitSettings
{
    /// <summary>Branch name template, for example <c>{user}/{type}/{ticket}-{description}</c>.</summary>
    public string BranchTemplate { get; set; } = "";

    public Dictionary<string, string> BranchVariables { get; set; } = [];

    /// <summary>Branch pull requests target (AU-22). Empty means the repository's default branch.</summary>
    public string BaseBranch { get; set; } = "";
}

public class ShellSettings
{
    /// <summary>Shell executable used to start agents. Empty means <c>$SHELL</c> (or PowerShell on Windows).</summary>
    public string Executable { get; set; } = "";
}

public class SituationSettings
{
    public const string Weeks = "weeks";
    public const string Sprint = "sprint";

    public bool Enabled { get; set; } = true;

    /// <summary><c>weeks</c> or <c>sprint</c>; anything else is read as <c>weeks</c> (R9).</summary>
    public string Scale { get; set; } = Weeks;

    /// <summary>Agent that writes summaries; empty values fall back to <see cref="AppConfig.BuiltInAgents"/> (CL-009).</summary>
    public BuiltInAgentSettings SummaryAgent { get; set; } = new();

    public static string NormalizeScale(string? scale) =>
        string.Equals(scale?.Trim(), Sprint, StringComparison.OrdinalIgnoreCase) ? Sprint : Weeks;
}

/// <summary>The service log under <c>&lt;data&gt;/logs</c> (R6, CL-011, ANALYSIS-008).</summary>
public class LoggingSettings
{
    public int RetentionDays { get; set; } = 14;
    public int MaxFileSizeMb { get; set; } = 50;

    /// <summary>Lowest level written: Trace, Debug, Information, Warning, Error or Critical.</summary>
    public string MinimumLevel { get; set; } = "Debug";
}

/// <summary>Terminal application opened for interactive agent sessions (R12).</summary>
public class TerminalSettings
{
    /// <summary>Terminal catalog id; empty means the platform default.</summary>
    public string Default { get; set; } = "";
}

/// <summary>AI Assistance wizard settings (R11).</summary>
public class AssistSettings
{
    /// <summary>The last agent chosen in the wizard (CL-017).</summary>
    public BuiltInAgentSettings LastAgent { get; set; } = new();
}
