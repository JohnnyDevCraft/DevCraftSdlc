using DevCraft.Core.Configuration;

namespace DevCraft.Core.Automation;

public sealed record BuiltInAgentChoice(string System, string Model, string? ThinkingLevel);

public sealed class AutomationOptions
{
    public string DataFolder { get; set; } = "";
    public int MaxConcurrentAgents { get; set; } = 2;
    public TimeSpan AgentTimeout { get; set; } = TimeSpan.FromMinutes(60);

    /// <summary>Automatic block resolution attempts per Feature and original stage (WI-133 R5.2); 0 means none.</summary>
    public int MaxBlockResolutionAttempts { get; set; } = 2;

    /// <summary>
    /// Kept for the <c>ReportedGrace</c> setting name. Interactive runs no longer use it: a reported run is asked to stop
    /// after <see cref="ReportSettle"/> and forced after <see cref="StopGrace"/> (Spec R4.2).
    /// </summary>
    public TimeSpan ReportedGrace { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>How long a stopping session gets to end by itself before it is forced (Spec R4.2, TASK-04A).</summary>
    public TimeSpan StopGrace { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>The longest stop grace allowed, so a service stop always fits the service manager's 60 s limit (code review #1).</summary>
    public static readonly TimeSpan MaxStopGrace = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How long after its report a run's agent may keep running (to print its last words) before DevCraft asks it to stop.
    /// </summary>
    public TimeSpan ReportSettle { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>Waits between checks while DevCraft stops sessions inline (cancel, shutdown, restart); tests advance a fake clock.</summary>
    public Action<TimeSpan> Pause { get; set; } = Thread.Sleep;

    /// <summary>
    /// Set when the service is stopping (Spec R6.1): no run of any kind starts after this, including operator requests.
    /// </summary>
    public bool Stopping
    {
        get => Volatile.Read(ref _stopping);
        set => Volatile.Write(ref _stopping, value);
    }

    private bool _stopping;

    /// <summary>
    /// When the loop first saw each open run's current wait marker, on the engine clock, with the marker's write time
    /// (WI-133 PD8; PR #11 review 3). Runtime state shared by the engines of successive ticks, like <see cref="Stopping"/>;
    /// a restart starts the grace again.
    /// </summary>
    public System.Collections.Concurrent.ConcurrentDictionary<Guid, InputWaitSeen> InputWaitsSeen { get; } = new();

    public string ApiBaseUrl { get; set; } = "http://127.0.0.1:5517";
    public string ApiToken { get; set; } = "";
    public BuiltInAgentChoice? BuiltInAgents { get; set; }
    public string BranchTemplate { get; set; } = "";
    public Dictionary<string, string> BranchVariables { get; set; } = [];
    public string BaseBranch { get; set; } = "";

    /// <summary>Contents of <c>soul.md</c>, given to every agent run (RT-10).</summary>
    public string Soul { get; set; } = "";

    /// <summary>The API token file agents read at call time; prompts never contain the token itself (CL-002).</summary>
    public string ApiTokenFile => Path.Combine(DataFolder, "api-token");

    /// <summary>The profile folder (<c>~/.DevCraft</c>) holding soul.md and DevCraft-API.md.</summary>
    public string ProfileFolder { get; set; } = Library.V1LibraryImporter.DefaultProfileFolder();

    /// <summary>The shared preamble's inputs (R2.5).</summary>
    public PreambleContext Preamble => new(ProfileFolder, ApiBaseUrl, ApiTokenFile);

    public string PromptFolder => Path.Combine(DataFolder, "prompts");
    public string RunLogFolder => Path.Combine(DataFolder, "runs");
    public string WorkFolder => Path.Combine(DataFolder, "work");

    /// <summary>Temporary folders of Build &amp; Test runs, one per run, named by the run (WI-145 R36).</summary>
    public string ValidationFolder => Path.Combine(DataFolder, "validation");

    /// <summary>The output of the commands DevCraft ran for Build &amp; Test runs, kept for <see cref="LogRetentionDays"/>.</summary>
    public string ValidationLogFolder => Path.Combine(DataFolder, "validation-logs");

    public int LogRetentionDays { get; set; } = 14;

    public static AutomationOptions From(AppConfig config, string dataFolder, string apiToken, string soul) => new()
    {
        DataFolder = dataFolder,
        MaxConcurrentAgents = Math.Max(1, config.Automation.MaxConcurrentAgents),
        AgentTimeout = TimeSpan.FromMinutes(Math.Max(1, config.Automation.AgentTimeoutMinutes)),
        MaxBlockResolutionAttempts = Math.Max(0, config.Automation.MaxBlockResolutionAttempts),
        StopGrace = TimeSpan.FromSeconds(Math.Clamp(config.Automation.StopGraceSeconds, 1, (int)MaxStopGrace.TotalSeconds)),
        ApiBaseUrl = $"http://127.0.0.1:{config.Api.Port}",
        ApiToken = apiToken,
        BuiltInAgents = string.IsNullOrWhiteSpace(config.BuiltInAgents.System)
            ? null
            : new BuiltInAgentChoice(
                config.BuiltInAgents.System,
                config.BuiltInAgents.Model,
                string.IsNullOrWhiteSpace(config.BuiltInAgents.ThinkingLevel) ? null : config.BuiltInAgents.ThinkingLevel),
        BranchTemplate = config.Git.BranchTemplate,
        BranchVariables = new Dictionary<string, string>(config.Git.BranchVariables),
        BaseBranch = config.Git.BaseBranch,
        Soul = soul,
        LogRetentionDays = Math.Max(1, config.Logging.RetentionDays),
    };
}

/// <summary>A wait marker as the loop saw it: the marker's write time and, on the engine clock, when the loop first saw that marker.</summary>
public readonly record struct InputWaitSeen(DateTime RecordedAt, DateTime SeenAt);
