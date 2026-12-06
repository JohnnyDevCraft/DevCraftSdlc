using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Tests;

/// <summary>
/// Whether a Feature run is attended (Spec R1.4, R1.6). Every run opens a terminal; the table only decides the
/// timeout rule and keeps the beta.12 launch decision as data.
/// </summary>
public class LaunchModesTests
{
    public static TheoryData<AutomationLevel, bool, bool, bool> Matrix()
    {
        var data = new TheoryData<AutomationLevel, bool, bool, bool>();
        foreach (var level in new[] { AutomationLevel.None, AutomationLevel.Gated, AutomationLevel.Full })
        foreach (var gated in new[] { false, true })
        foreach (var requested in new[] { false, true })
        {
            var expected = level switch
            {
                AutomationLevel.None => true,
                AutomationLevel.Gated => gated && requested,
                _ => false,
            };
            data.Add(level, gated, requested, expected);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Matrix))]
    public void Attended_Table(AutomationLevel level, bool agentGated, bool runRequested, bool expected)
    {
        Assert.Equal(expected, LaunchModes.Attended(level, agentGated, runRequested));
    }

    [Fact]
    public void Attended_FullIsNeverAttended_EvenWhenRequested()
    {
        Assert.False(LaunchModes.Attended(AutomationLevel.Full, agentGated: true, runRequested: true));
    }
}
