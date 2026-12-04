using DevCraft.Cli.Menus;
using DevCraft.Cli.Scope;
using DevCraft.Core.Api;
using DevCraft.Service.Tests;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>The CLI client against the real service (Beta 12 TEST-015, TEST-009 integration).</summary>
[Collection("Service")]
public sealed class CliServiceIntegrationTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public CliServiceIntegrationTests(ServiceFactory factory) => _factory = factory;

    [Fact]
    public async Task AuthenticatesWithTokenFile()
    {
        using var harness = new CliIntegrationHarness(_factory);

        var groups = await harness.Client.GetRepoGroupsAsync();

        Assert.Equal(ApiResultKind.Ok, groups.Kind);
        Assert.Contains(harness.Recorder.Requests, r => r.Path == "/api/repo-groups");
    }

    [Fact]
    public async Task WrongTokenShowsUnauthorizedWithoutToken()
    {
        var wrong = Path.Combine(Path.GetTempPath(), "devcraft-wrong-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(wrong, "wrong-token-value-1234567890");
        using var harness = new CliIntegrationHarness(_factory, wrong);

        var groups = await harness.Client.GetRepoGroupsAsync();

        Assert.Equal(ApiResultKind.Unauthorized, groups.Kind);
        Assert.DoesNotContain("wrong-token-value", groups.Message);
        Assert.DoesNotContain(_factory.Token, groups.Message);
        File.Delete(wrong);
    }

    [Fact]
    public void DataFolderMismatchShowsRecovery()
    {
        var other = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "devcraft-other-" + Guid.NewGuid().ToString("N"))).FullName;
        File.Copy(Path.Combine(_factory.DataFolder, "api-token"), Path.Combine(other, "api-token"));
        using var harness = new CliIntegrationHarness(_factory, Path.Combine(other, "api-token"));
        var console = new FakeConsoleInteraction([], ["Exit"]);
        var opened = false;

        new CliStartup(harness.Client, console, new ServiceUnavailableMenu(console, () => null, "AppConfig.json", 5517))
            .Run(_ => opened = true, () => new ApiResult<LaunchScope>(ApiResultKind.Ok, null, LaunchScope.Global), harness.LaunchDirectory);

        Assert.False(opened);
        Assert.Equal(ServiceUnavailableMenu.Choices, console.SelectChoices.Single());
        Assert.Contains(console.StatusMessages, m => m.Contains(other, StringComparison.Ordinal) && m.Contains(_factory.DataFolder, StringComparison.Ordinal));
        Assert.DoesNotContain(console.StatusMessages, m => m.Contains(_factory.Token, StringComparison.Ordinal));
        Directory.Delete(other, recursive: true);
    }

    [Fact]
    public void MenuFromAnyDirectoryCreatesNoLegacyFiles()
    {
        using var harness = new CliIntegrationHarness(_factory);
        var before = harness.Files();
        // Each entry is followed by Back so a built section returns to the main menu; the main menu treats Back as a no-op.
        var console = new FakeConsoleInteraction([], [.. MainMenu.Entries.Where(e => e != MainMenu.Exit).SelectMany(e => new[] { e, "Back" }), MainMenu.Exit]);
        var opened = false;

        new CliStartup(harness.Client, console, new ServiceUnavailableMenu(console, () => null, "AppConfig.json", 5517))
            .Run(session => { opened = true; new MainMenu(session).Run(); },
                () => new LaunchScopeService(new FakeGitRunner().On("rev-parse --show-toplevel", 128), harness.Client, console).Resolve(harness.LaunchDirectory),
                harness.LaunchDirectory);

        Assert.True(opened);
        Assert.Equal(before, harness.Files());
        Assert.False(Directory.Exists(Path.Combine(harness.LaunchDirectory, ".devcraft")));
        Assert.Equal("Scope: Global", CliScopeHeader.Label);
        CliScopeHeader.Label = null;
    }
}
