using DevCraft.Core.Automation;
using DevCraft.Core.Configuration;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Launching;

namespace DevCraft.Core.Tests.Launching;

/// <summary>Open in Terminal on Linux with no terminal chosen (PR #16 review S5) and the multi-repo chooser (S6).</summary>
public sealed class LaunchResolverTests : IDisposable
{
    private readonly TestDirectory _dir = new();
    private readonly DevCraftDbContext _db;

    public LaunchResolverTests() => _db = _dir.CreateContext();

    public void Dispose()
    {
        _db.Dispose();
        _dir.Dispose();
    }

    private static IReadOnlyList<(TerminalEntry Entry, bool Available)> LinuxWith(params string[] available) =>
        TerminalCatalog.For(TerminalPlatform.Linux).Select(t => (t, available.Contains(t.Id))).ToList();

    private LaunchResolver Resolver(IReadOnlyList<(TerminalEntry Entry, bool Available)> terminals, string? chosen = null)
    {
        var config = new AppConfig();
        config.Terminal.Default = chosen ?? "";
        return new LaunchResolver(_db, [], config, TerminalPlatform.Linux, terminals, _ => true);
    }

    private (Feature Feature, RepoGroup Group) FeatureWithCopy()
    {
        var (project, _, feature) = Seed.Feature(_db, FeatureStatus.Implementation);
        var group = new RepoGroup { Name = "G", Path = "/g", SortOrder = 1 };
        _db.RepoGroups.Add(group);
        _db.SaveChanges();
        var repo = new Repo { ProjectId = project.Id, RepoGroupId = group.Id, FolderName = "own" };
        _db.Repos.Add(repo);
        _db.SaveChanges();
        feature.RepoId = repo.Id;
        _db.SaveChanges();
        return (feature, group);
    }

    private void Sibling(Feature feature, RepoGroup group, string project, string folder, FeatureStatus status)
    {
        var p = new Project { Name = project, RemoteRepoUrl = "https://example.test/" + folder };
        _db.Projects.Add(p);
        _db.SaveChanges();
        var repo = new Repo { ProjectId = p.Id, RepoGroupId = group.Id, FolderName = folder };
        _db.Repos.Add(repo);
        _db.SaveChanges();
        _db.Features.Add(new Feature { Name = folder, Status = status, ProjectId = p.Id, WorkItemId = feature.WorkItemId, RepoId = repo.Id });
        _db.SaveChanges();
    }

    [Fact]
    public void DebianDefaultWithoutFolderFlagFallsBackToAFolderCapableTerminal()
    {
        var (feature, _) = FeatureWithCopy();
        var resolver = Resolver(LinuxWith("x-terminal-emulator", "gnome-terminal"));

        var targets = resolver.Targets(feature.Id)!;
        var plan = resolver.Resolve(LaunchTarget.Terminal, feature.Id, null);

        Assert.True(targets.Terminal.Enabled, targets.Terminal.Reason);
        Assert.Equal("GNOME Terminal", targets.Terminal.App);
        Assert.Equal("gnome-terminal", plan.Launch!.File);
    }

    [Fact]
    public void ChosenTerminalWithoutFolderFlagIsStillRefusedWithItsReason()
    {
        var (feature, _) = FeatureWithCopy();

        var targets = Resolver(LinuxWith("x-terminal-emulator", "gnome-terminal"), "x-terminal-emulator").Targets(feature.Id)!;

        Assert.False(targets.Terminal.Enabled);
    }

    [Fact]
    public void CompleteSiblingsCopyIsNotOffered()
    {
        var (feature, group) = FeatureWithCopy();
        Sibling(feature, group, "Other", "other", FeatureStatus.Complete);
        Sibling(feature, group, "Live", "live", FeatureStatus.Planning);

        var copies = Resolver(LinuxWith("gnome-terminal")).Targets(feature.Id)!.Copies;

        Assert.Equal(["own", "live"], copies.Select(c => Path.GetFileName(c.Path)));
    }
}
