using DevCraft.Cli.Agents;
using DevCraft.Core.Configuration;

namespace DevCraft.Cli.Tests.Beta12;

public sealed class AgentSelectionPromptTests
{
    [Fact]
    public void PreselectsLastAgentThenBuiltIn()
    {
        var claude = TestData.System("Claude Code");
        var codex = TestData.System("Codex", models: ["gpt-5", "gpt-5-mini"]);
        var config = new AppConfig();
        config.BuiltInAgents = new BuiltInAgentSettings { System = "Claude Code", Model = "opus", ThinkingLevel = "high" };
        config.Assist.LastAgent = new BuiltInAgentSettings { System = "Codex", Model = "gpt-5-mini", ThinkingLevel = "" };
        var console = new FakeConsoleInteraction([]);

        var choice = new AgentSelectionPrompt(console).Choose([claude, codex], config);

        Assert.StartsWith("Codex", console.SelectChoices[0][0]);
        Assert.StartsWith("gpt-5-mini", console.SelectChoices[1][0]);
        Assert.Equal(codex.Id, choice!.System.Id);
        Assert.Equal("gpt-5-mini", choice.Model);

        var noLast = new AppConfig { BuiltInAgents = config.BuiltInAgents };
        var console2 = new FakeConsoleInteraction([]);
        var builtIn = new AgentSelectionPrompt(console2).Choose([codex, claude], noLast);

        Assert.StartsWith("Claude Code", console2.SelectChoices[0][0]);
        Assert.Equal("opus", builtIn!.Model);
        Assert.Equal("high", builtIn.ThinkingLevel);
    }

    [Fact]
    public void ListsOnlyActiveSystems()
    {
        var console = new FakeConsoleInteraction([]);

        new AgentSelectionPrompt(console).Choose([TestData.System("Claude Code"), TestData.System("Retired", active: false)], new AppConfig());

        Assert.DoesNotContain(console.SelectChoices[0], c => c.StartsWith("Retired", StringComparison.Ordinal));
    }

    [Fact]
    public void NoActiveSystemSaysWhereToConfigure()
    {
        var console = new FakeConsoleInteraction([]);

        var choice = new AgentSelectionPrompt(console).Choose([TestData.System("Retired", active: false)], new AppConfig());

        Assert.Null(choice);
        Assert.Contains(console.StatusMessages, m => m.Contains("Agents > Agent Systems", StringComparison.Ordinal));
    }
}
