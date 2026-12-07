using DevCraft.Core.Automation;
using DevCraft.Core.Configuration;

namespace DevCraft.Core.Tests;

/// <summary>WI-133 R5.2, PD6: the attempt limit comes from AppConfig.json; 0 is allowed and negative values become 0.</summary>
public class AutomationOptionsTests
{
    [Theory]
    [InlineData(-3, 0)]
    [InlineData(0, 0)]
    [InlineData(2, 2)]
    [InlineData(5, 5)]
    public void MaxBlockResolutionAttempts_NegativeClampedTo0_ZeroAllowed(int configured, int expected)
    {
        var config = new AppConfig();
        config.Automation.MaxBlockResolutionAttempts = configured;

        var options = AutomationOptions.From(config, "/data", "token", "");

        Assert.Equal(expected, options.MaxBlockResolutionAttempts);
    }

    [Fact]
    public void MaxBlockResolutionAttempts_DefaultsTo2()
    {
        Assert.Equal(2, new AutomationOptions().MaxBlockResolutionAttempts);
        Assert.Equal(2, new AppConfig().Automation.MaxBlockResolutionAttempts);
    }
}
