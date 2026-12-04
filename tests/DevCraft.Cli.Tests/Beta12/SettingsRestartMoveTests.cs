using System.Net;
using DevCraft.Cli.Settings;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>S10: a port or data-folder change restarts the service found by the old settings and asks for a relaunch.</summary>
public sealed class SettingsRestartMoveTests
{
    [Theory]
    [InlineData("dataFolder", "/other/data")]
    [InlineData("api.port", "5600")]
    public void RestartStopsTheServiceFromBeforeTheSave(string path, string value)
    {
        var saved = false;
        var before = new List<RecordingServiceManager>();
        var after = new List<RecordingServiceManager>();
        var api = SettingsTestData.Api().On("PUT", "/api/settings", _ =>
        {
            saved = true;
            return (HttpStatusCode.OK, "{\"ok\":true,\"restartRequired\":true}");
        });
        var console = new FakeConsoleInteraction([], [SettingsRestart.RestartNow]);
        console.EnqueueFieldEdit(new Dictionary<string, string> { [path] = value });
        var editor = new SettingsEditor(CliSessions.Create(api, console), () =>
        {
            // The real factory reads AppConfig.json, so a manager built after the save looks in the new folder.
            var manager = new RecordingServiceManager();
            (saved ? after : before).Add(manager);
            return manager;
        });

        editor.EditGroup(SettingsGroups.Containing(path));

        Assert.Empty(after);
        Assert.Equal(["stop", "start"], before.Single().Calls);
    }

    [Theory]
    [InlineData("dataFolder", "/other/data")]
    [InlineData("api.port", "5600")]
    public void MovedServiceAsksForCliRelaunch(string path, string value)
    {
        var console = new FakeConsoleInteraction([], [SettingsRestart.NotNow]);
        console.EnqueueFieldEdit(new Dictionary<string, string> { [path] = value });
        var editor = new SettingsEditor(CliSessions.Create(SettingsTestData.Api(), console), () => new RecordingServiceManager());

        editor.EditGroup(SettingsGroups.Containing(path));

        Assert.Contains(SettingsRestart.Relaunch, console.StatusMessages);
    }

    [Fact]
    public void OtherRestartFieldDoesNotAskForRelaunch()
    {
        var console = new FakeConsoleInteraction([], [SettingsRestart.NotNow]);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["git.baseBranch"] = "develop" });
        var editor = new SettingsEditor(CliSessions.Create(SettingsTestData.Api(), console), () => new RecordingServiceManager());

        editor.EditGroup(SettingsGroups.Containing("git.baseBranch"));

        Assert.DoesNotContain(SettingsRestart.Relaunch, console.StatusMessages);
    }
}
