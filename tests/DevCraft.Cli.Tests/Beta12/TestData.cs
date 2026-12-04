using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Beta12;

internal static class TestData
{
    public static AgentSystem System(string name, bool active = true, params string[] models)
    {
        var system = new AgentSystem { Name = name, Executable = name.ToLowerInvariant(), Active = active, Arguments = "-p", InteractiveArguments = "--interactive", ModelArg = "--model", ThinkingLevelArg = "--effort" };
        foreach (var model in models.Length == 0 ? ["sonnet", "opus"] : models)
        {
            system.Models.Add(new AgentSystemModel { Name = model, Value = model, AgentSystemId = system.Id });
        }

        system.ThinkingLevels.Add(new AgentThinkingLevel { Name = "medium", Value = "medium", AgentSystemId = system.Id });
        system.ThinkingLevels.Add(new AgentThinkingLevel { Name = "high", Value = "high", AgentSystemId = system.Id });
        return system;
    }
}
