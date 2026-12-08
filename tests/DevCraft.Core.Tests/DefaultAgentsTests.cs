using DevCraft.Core.Automation;

namespace DevCraft.Core.Tests;

/// <summary>WI-133 TASK-008: the default personas seeded for new installs match the managed-run protocol.</summary>
public class DefaultAgentsTests
{
    [Fact]
    public void SeededPersonas_DoNotTellAgentsToAskInTheTerminal()
    {
        string[] forbidden = ["only the operator can", "ask the operator", "operator is watching", "in the terminal"];

        foreach (var (name, prompt) in DefaultAgentPrompts.Workflow.Values)
        {
            foreach (var phrase in forbidden)
            {
                Assert.False(prompt.Contains(phrase, StringComparison.OrdinalIgnoreCase), $"The {name} persona says \"{phrase}\".");
            }
        }
    }
}
