using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.Launching;
using DevCraft.Core.Tests;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests;

/// <summary>
/// POST /api/launch and GET /api/features/{id}/launch-targets (WI-143 R1.6, R1.10, R2.2-R2.5): the folder comes from
/// stored records only, nothing is written, and every refusal says what to do.
/// </summary>
[Collection("Service")]
public class LaunchApiTests : IClassFixture<ServiceFactory>, IDisposable
{
    private readonly ServiceFactory _factory;
    private readonly GitSandbox _sandbox = new();

    public LaunchApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
        _factory.Launches.Clear();
        _factory.Editors.Reset();
        _factory.Terminals.Reset();
        Config.Editor.VsCode.Id = "";
        Config.Editor.VsCode.Path = "";
        Config.Terminal.Default = "";
    }

    private DevCraft.Core.Configuration.AppConfig Config => _factory.Services.GetRequiredService<ServiceEnvironment>().Config;

    public void Dispose()
    {
        _factory.Editors.Reset();
        _factory.Terminals.Reset();
        Config.Editor.VsCode.Id = "";
        Config.Terminal.Default = "";
        _sandbox.Dispose();
    }

    /// <summary>A Work Item with one Feature per folder in one group; the first Feature is returned with every Feature's id and repo.</summary>
    private (Guid FeatureId, List<(Guid FeatureId, Guid RepoId, string Path)> All, Guid GroupId) Seed(FeatureStatus status, params string[] folders)
    {
        foreach (var folder in folders)
        {
            Directory.CreateDirectory(Path.Combine(_sandbox.Root, folder));
        }

        return _factory.WithDb(db =>
        {
            var group = new RepoGroup { Name = "Launch" + Guid.NewGuid().ToString("N")[..6], Path = _sandbox.Root, SortOrder = 50 };
            var item = new WorkItem { Name = "Launch item", Number = Random.Shared.Next(100_000, 900_000), Status = WorkItemStatus.InProgress };
            var all = new List<(Guid, Guid, string)>();
            foreach (var folder in folders)
            {
                var project = new Project { Name = folder + Guid.NewGuid().ToString("N")[..4], RemoteRepoUrl = "https://example.test/" + folder };
                var repo = new Repo { Project = project, RepoGroup = group, FolderName = folder };
                var feature = new Feature { Name = "F " + folder, Status = status, Project = project, WorkItem = item, Repo = repo, Branch = "feature/x" };
                db.Features.Add(feature);
                db.SaveChanges();
                all.Add((feature.Id, repo.Id, Path.Combine(_sandbox.Root, folder)));
            }

            return (all[0].Item1, all, group.Id);
        });
    }

    private Guid Copyless() => _factory.WithDb(db =>
    {
        var project = new Project { Name = "Copyless" + Guid.NewGuid().ToString("N")[..6], RemoteRepoUrl = "https://example.test/c" };
        var item = new WorkItem { Name = "Copyless", Number = Random.Shared.Next(100_000, 900_000), Status = WorkItemStatus.InProgress };
        var feature = new Feature { Name = "Copyless", Status = FeatureStatus.Discovery, Project = project, WorkItem = item };
        db.Features.Add(feature);
        db.SaveChanges();
        return feature.Id;
    });

    private Task<HttpResponseMessage> Launch(object body) => _factory.Authorized().PostAsJsonAsync("/api/launch", body);

    private static async Task<string> Error(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonObject>())!["error"]!.GetValue<string>();

    [Fact]
    public async Task OpensFeatureCopyWithoutWrites()
    {
        var (featureId, all, _) = Seed(FeatureStatus.Implementation, "api");
        var before = _factory.WithDb(db => db.Features.Where(f => f.Id == featureId).Select(f => new { f.RepoId, f.Branch, f.Status, f.StatusChangedAt, f.RunRequested }).Single());
        var runsBefore = _factory.WithDb(db => db.AgentRuns.Count());

        var response = await Launch(new { target = "vscode", featureId });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var launch = Assert.Single(_factory.Launches.Launches);
        Assert.Equal("/usr/bin/open", launch.File);
        Assert.Equal(["-a", ScriptedEditorDiscoverer.Stable.Path, all[0].Path], launch.Arguments);
        var after = _factory.WithDb(db => db.Features.Where(f => f.Id == featureId).Select(f => new { f.RepoId, f.Branch, f.Status, f.StatusChangedAt, f.RunRequested }).Single());
        Assert.Equal(before, after);
        Assert.Equal(runsBefore, _factory.WithDb(db => db.AgentRuns.Count()));
        Assert.DoesNotContain(_factory.Launcher.Launches, l => l.WorkingDirectory == all[0].Path);
    }

    [Fact]
    public async Task OpensTerminalAtCopy()
    {
        var (featureId, all, _) = Seed(FeatureStatus.Implementation, "api");

        var response = await Launch(new { target = "terminal", featureId });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var launch = Assert.Single(_factory.Launches.Launches);
        Assert.Equal(["-a", "Terminal", all[0].Path], launch.Arguments);
    }

    [Fact]
    public async Task RefusesWhenNoCopy()
    {
        var featureId = Copyless();

        var response = await Launch(new { target = "vscode", featureId });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(LaunchResolver.NoCopy, await Error(response));
        Assert.Empty(_factory.Launches.Launches);
    }

    [Fact]
    public async Task RefusesWhenFolderMissing()
    {
        var (featureId, all, _) = Seed(FeatureStatus.Implementation, "gone");
        Directory.Delete(all[0].Path);

        var response = await Launch(new { target = "terminal", featureId });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(LaunchResolver.FolderMissing(all[0].Path), await Error(response));
    }

    [Fact]
    public async Task RefusesWhenNoVsCodeDetected()
    {
        var (featureId, _, _) = Seed(FeatureStatus.Implementation, "api");
        _factory.Editors.Installs = [];

        var response = await Launch(new { target = "vscode", featureId });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(EditorChoice.NoneFound, await Error(response));
    }

    [Fact]
    public async Task RefusesWhenTerminalNotFolderSupported()
    {
        var (featureId, _, _) = Seed(FeatureStatus.Implementation, "api");
        _factory.Terminals.Platform = TerminalPlatform.Linux;
        _factory.Terminals.Installed.Add("x-terminal-emulator");
        Config.Terminal.Default = "x-terminal-emulator";

        var response = await Launch(new { target = "terminal", featureId });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("System default (x-terminal-emulator) is not supported for Open in Terminal; choose another terminal in Settings.", await Error(response));
        Assert.Empty(_factory.Launches.Launches);
    }

    [Fact]
    public async Task EmptyEditorSelectionUsesFirstDetected()
    {
        var (featureId, _, _) = Seed(FeatureStatus.Implementation, "api");
        var insiders = new EditorInstall("vscode-insiders:/Applications/Visual Studio Code - Insiders.app", "Visual Studio Code - Insiders",
            "/Applications/Visual Studio Code - Insiders.app", "Visual Studio Code - Insiders");
        _factory.Editors.Installs = [insiders, ScriptedEditorDiscoverer.Stable];

        var response = await Launch(new { target = "vscode", featureId });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(insiders.Path, Assert.Single(_factory.Launches.Launches).Arguments[1]);
    }

    [Fact]
    public async Task StaleEditorSelectionRefusedNotReplaced()
    {
        var (featureId, _, _) = Seed(FeatureStatus.Implementation, "api");
        Config.Editor.VsCode.Id = "vscode:/Users/me/Applications/Visual Studio Code.app";
        Config.Editor.VsCode.Path = "/Users/me/Applications/Visual Studio Code.app";

        var response = await Launch(new { target = "vscode", featureId });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(EditorChoice.Stale("/Users/me/Applications/Visual Studio Code.app"), await Error(response));
        Assert.Empty(_factory.Launches.Launches);
        Assert.Equal("vscode:/Users/me/Applications/Visual Studio Code.app", Config.Editor.VsCode.Id);
    }

    /// <summary>PR #16 review nit: input that can never succeed is a 400, not a 409.</summary>
    [Fact]
    public async Task BadInputIsBadRequest()
    {
        var (featureId, _, _) = Seed(FeatureStatus.Implementation, "api");

        var target = await Launch(new { target = "emacs", featureId });
        var noId = await Launch(new { target = "vscode" });

        Assert.Equal(HttpStatusCode.BadRequest, target.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noId.StatusCode);
        Assert.Empty(_factory.Launches.Launches);
    }

    [Fact]
    public async Task RejectsRepoNotHeldByWorkItem()
    {
        var (featureId, all, _) = Seed(FeatureStatus.Implementation, "api", "web");
        var (_, others, _) = Seed(FeatureStatus.Implementation, "other");

        var foreign = await Launch(new { target = "vscode", featureId, repoId = others[0].RepoId });
        var sibling = await Launch(new { target = "vscode", featureId, repoId = all[1].RepoId });

        Assert.Equal(HttpStatusCode.BadRequest, foreign.StatusCode);
        Assert.Equal(HttpStatusCode.OK, sibling.StatusCode);
        Assert.Equal(all[1].Path, Assert.Single(_factory.Launches.Launches).Arguments[2]);
    }

    [Theory]
    [InlineData(FeatureStatus.Implementation)]
    [InlineData(FeatureStatus.Complete)]
    [InlineData(FeatureStatus.Canceled)]
    public async Task WorksWhileRunningAndForCompletedFeature(FeatureStatus status)
    {
        var (featureId, _, _) = Seed(status, "api");
        if (status == FeatureStatus.Implementation)
        {
            _factory.WithDb(db =>
            {
                db.AgentRuns.Add(new AgentRun { Kind = AgentRunKind.StepAgent, FeatureId = featureId, Status = status, StartedAt = DateTime.UtcNow });
                return db.SaveChanges();
            });
        }

        var response = await Launch(new { target = "terminal", featureId });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task OpensRepoByIdForGroupDetail()
    {
        var (_, all, _) = Seed(FeatureStatus.Implementation, "api");

        var response = await Launch(new { target = "terminal", repoId = all[0].RepoId });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(all[0].Path, Assert.Single(_factory.Launches.Launches).WorkingDirectory);
    }

    [Fact]
    public async Task UnknownFeatureIsNotFound()
    {
        var response = await Launch(new { target = "vscode", featureId = Guid.NewGuid() });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task MultiRepoListsHeldCopiesOwnFirst()
    {
        var (_, all, _) = Seed(FeatureStatus.Implementation, "zeta", "alpha");
        var (single, _, _) = Seed(FeatureStatus.Implementation, "solo");
        var client = _factory.Authorized();

        var targets = await client.GetFromJsonAsync<JsonObject>($"/api/features/{all[0].FeatureId}/launch-targets");
        var one = await client.GetFromJsonAsync<JsonObject>($"/api/features/{single}/launch-targets");

        var copies = targets!["copies"]!.AsArray();
        Assert.Equal([all[0].RepoId, all[1].RepoId], copies.Select(c => c!["repoId"]!.GetValue<Guid>()));
        Assert.True(copies[0]!["own"]!.GetValue<bool>());
        Assert.True(targets["vsCode"]!["enabled"]!.GetValue<bool>());
        Assert.True(targets["terminal"]!["enabled"]!.GetValue<bool>());
        Assert.Single(one!["copies"]!.AsArray());
    }

    [Fact]
    public async Task LaunchTargetsDisabledWithReasonWhenNoCopy()
    {
        var featureId = Copyless();

        var targets = await _factory.Authorized().GetFromJsonAsync<JsonObject>($"/api/features/{featureId}/launch-targets");

        Assert.False(targets!["vsCode"]!["enabled"]!.GetValue<bool>());
        Assert.Equal(LaunchResolver.NoCopy, targets["vsCode"]!["reason"]!.GetValue<string>());
        Assert.Empty(targets["copies"]!.AsArray());
    }
}
