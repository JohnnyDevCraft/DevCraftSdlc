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

    /// <summary>Trello lists the service watches for new cards (WI-13).</summary>
    public List<TrelloWatcherSettings> TrelloWatchers { get; set; } = [];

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
    public int LoopIntervalSeconds { get; set; } = 60;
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
    public bool Enabled { get; set; } = true;
    public string Scale { get; set; } = "weeks";
}

/// <summary>
/// One Trello watcher: new cards in <see cref="SourceList"/> become Work Items (Full automation) and are moved to
/// <see cref="TargetList"/>. The key and token are read from the operator's shell environment (WI-16).
/// </summary>
public class TrelloWatcherSettings
{
    public string Name { get; set; } = "";
    public bool Enabled { get; set; } = true;

    /// <summary>Board URL, short link or ID.</summary>
    public string Board { get; set; } = "";

    /// <summary>List name or ID to watch.</summary>
    public string SourceList { get; set; } = "";

    /// <summary>List name or ID cards move to after import.</summary>
    public string TargetList { get; set; } = "";

    /// <summary>Marks imported Work Items Ready, so agents start without the operator's approval. Off by default.</summary>
    public bool AutoReady { get; set; }

    public int IntervalSeconds { get; set; } = 60;
    public string ApiKeyVariable { get; set; } = "TRELLO_KEY";
    public string TokenVariable { get; set; } = "TRELLO_TOKEN";
}
