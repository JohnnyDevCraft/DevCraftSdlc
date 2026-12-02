using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Tests;

/// <summary>The launch-mode table of WI-4 R3.1 and R3.2.</summary>
public class LaunchModesTests
{
    public static TheoryData<AutomationLevel, bool, bool, AgentRunKind, bool> Matrix()
    {
        var data = new TheoryData<AutomationLevel, bool, bool, AgentRunKind, bool>();
        foreach (var level in new[] { AutomationLevel.None, AutomationLevel.Gated, AutomationLevel.Full })
        foreach (var gated in new[] { false, true })
        foreach (var requested in new[] { false, true })
        foreach (var kind in new[] { AgentRunKind.StepAgent, AgentRunKind.Blocked })
        {
            var expected = level switch
            {
                AutomationLevel.None => true,
                AutomationLevel.Gated => gated && requested,
                _ => false,
            };
            data.Add(level, gated, requested, kind, expected);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Matrix))]
    public void Interactive_FollowsTheLaunchModeTable(AutomationLevel level, bool agentGated, bool runRequested, AgentRunKind kind, bool expected)
    {
        Assert.Equal(expected, LaunchModes.Interactive(level, agentGated, runRequested, kind));
    }

    [Fact]
    public void Interactive_FullIsNeverInteractive_EvenWhenRequestedAndBlocked()
    {
        Assert.False(LaunchModes.Interactive(AutomationLevel.Full, agentGated: true, runRequested: true, AgentRunKind.Blocked));
    }
}
