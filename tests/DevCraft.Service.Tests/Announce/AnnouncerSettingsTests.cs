using DevCraft.Core.Configuration;
using DevCraft.Core.Automation;
using DevCraft.Service.Announce;

namespace DevCraft.Service.Tests.Announce;

/// <summary>
/// PR #15 review S2: the announcer applies the scheduler's slot count and resolution limit, which the engine reads once at
/// start, so an unsaved-for-restart change never makes them disagree. The Announce toggle stays live (R9.1).
/// </summary>
public class AnnouncerSettingsTests
{
    [Fact]
    public void LimitsComeFromEngineOptions_ToggleFromLiveConfig()
    {
        var options = new AutomationOptions { MaxConcurrentAgents = 3, MaxBlockResolutionAttempts = 1 };
        var config = new AppConfig();
        config.Announce.Enabled = true;
        config.Automation.MaxConcurrentAgents = 7;
        config.Automation.MaxBlockResolutionAttempts = 5;

        var settings = AnnounceServices.Settings(config, options);

        Assert.True(settings.Enabled);
        Assert.Equal(3, settings.MaxConcurrentAgents);
        Assert.Equal(1, settings.ResolutionLimit);
    }

    [Fact]
    public void LimitsAreClamped()
    {
        var settings = AnnounceServices.Settings(new AppConfig(), new AutomationOptions { MaxConcurrentAgents = 0, MaxBlockResolutionAttempts = -1 });

        Assert.False(settings.Enabled);
        Assert.Equal(1, settings.MaxConcurrentAgents);
        Assert.Equal(0, settings.ResolutionLimit);
    }
}
