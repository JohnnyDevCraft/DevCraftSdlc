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

    /// <summary>WI-132 TEST-186 (R4.2): new installs get personas that read through the manifest, not "comments since".</summary>
    [Fact]
    public void SeededPersonasReferenceManifest()
    {
        foreach (var (name, prompt) in DefaultAgentPrompts.Workflow.Values)
        {
            Assert.True(prompt.Contains("manifest", StringComparison.OrdinalIgnoreCase), $"The {name} persona does not mention the Feature manifest.");
            Assert.False(prompt.Contains("since your last run", StringComparison.OrdinalIgnoreCase), $"The {name} persona still reads comments since the last run.");
            Assert.False(prompt.Contains("Read the Feature context", StringComparison.OrdinalIgnoreCase), $"The {name} persona still reads the old context.");
        }

        foreach (var (name, prompt) in DefaultAgentPrompts.Reviews)
        {
            Assert.True(prompt.Contains("manifest", StringComparison.OrdinalIgnoreCase), $"The {name} persona does not mention the Feature manifest.");
        }
    }
}
