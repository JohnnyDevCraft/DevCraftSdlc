using DevCraft.Core.Configuration;

namespace DevCraft.Core.Automation;

public sealed record BuiltInAgentChoice(string System, string Model, string? ThinkingLevel);

public sealed class AutomationOptions
{
    public string DataFolder { get; set; } = "";
    public int MaxConcurrentAgents { get; set; } = 2;
    public TimeSpan AgentTimeout { get; set; } = TimeSpan.FromMinutes(60);

    /// <summary>A reported run whose process keeps running is stopped after this grace period.</summary>
    public TimeSpan ReportedGrace { get; set; } = TimeSpan.FromMinutes(2);

    public string ApiBaseUrl { get; set; } = "http://127.0.0.1:5517";
    public string ApiToken { get; set; } = "";
    public BuiltInAgentChoice? BuiltInAgents { get; set; }
    public string BranchTemplate { get; set; } = "";
    public Dictionary<string, string> BranchVariables { get; set; } = [];
    public string BaseBranch { get; set; } = "";

    /// <summary>Contents of <c>soul.md</c>, given to every agent run (RT-10).</summary>
    public string Soul { get; set; } = "";

    public string PromptFolder => Path.Combine(DataFolder, "prompts");
    public string RunLogFolder => Path.Combine(DataFolder, "runs");
    public string WorkFolder => Path.Combine(DataFolder, "work");

    public static AutomationOptions From(AppConfig config, string dataFolder, string apiToken, string soul) => new()
    {
        DataFolder = dataFolder,
        MaxConcurrentAgents = Math.Max(1, config.Automation.MaxConcurrentAgents),
        AgentTimeout = TimeSpan.FromMinutes(Math.Max(1, config.Automation.AgentTimeoutMinutes)),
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
    };
}
