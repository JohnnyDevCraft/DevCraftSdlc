using DevCraft.Service.Tests;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>
/// The real service in memory whose agent launcher only records, so a test can run an automation tick safely. The
/// built-in agent is "Claude Code" with model "sonnet"; seed an Agent System of that name for WorkItem Init to start.
/// </summary>
public sealed class RecordingLauncherServiceFactory : ServiceFactory
{
    public const string AgentSystemName = "Claude Code";
    public const string Model = "sonnet";

    public RecordingLauncherServiceFactory()
    {
        var data = Path.Combine(Root, "data").Replace("\\", "\\\\");
        File.WriteAllText(Path.Combine(Root, "AppConfig.json"),
            "{ \"DataFolder\": \"" + data + "\", \"BuiltInAgents\": { \"System\": \"" + AgentSystemName + "\", \"Model\": \"" + Model + "\", \"ThinkingLevel\": \"\" } }");
    }
}
