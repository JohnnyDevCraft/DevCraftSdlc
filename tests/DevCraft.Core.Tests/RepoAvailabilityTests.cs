using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Tests;

public class RepoAvailabilityTests
{
    private sealed class World : IDisposable
    {
        public World()
        {
            Db = Dir.CreateContext();
            GroupA = new RepoGroup { Name = "A", Path = "/a", SortOrder = 1 };
            GroupB = new RepoGroup { Name = "B", Path = "/b", SortOrder = 2 };
            Api = new Project { Name = "Api", RemoteRepoUrl = "https://example.test/api" };
            Web = new Project { Name = "Web", RemoteRepoUrl = "https://example.test/web" };
            Other = new Project { Name = "Other", RemoteRepoUrl = "https://example.test/other" };
            foreach (var group in new[] { GroupA, GroupB })
            {
                Db.Repos.Add(new Repo { Project = Api, RepoGroup = group, FolderName = "api" });
                Db.Repos.Add(new Repo { Project = Web, RepoGroup = group, FolderName = "web" });
                Db.Repos.Add(new Repo { Project = Other, RepoGroup = group, FolderName = "other" });
            }

            Db.SaveChanges();
        }

        public TestDirectory Dir { get; } = new();
        public DevCraftDbContext Db { get; }
        public FakeGitInspector Git { get; } = new();
        public RepoGroup GroupA { get; }
        public RepoGroup GroupB { get; }
        public Project Api { get; }
        public Project Web { get; }
        public Project Other { get; }

        public FakeClock Clock { get; } = new();

        public RepoAvailability Availability(string baseBranch = "") => new(Db, Git, baseBranch, Clock);

        public Feature AddFeature(Project project, RepoGroup? group, FeatureStatus status, int number, string? branch = null, WorkItem? workItem = null)
        {
            workItem ??= new WorkItem { Name = "Item " + number, Number = number, Status = WorkItemStatus.InProgress };
            var feature = new Feature
            {
                Name = "Feature " + number, Project = project, WorkItem = workItem, Status = status, Branch = branch,
                Repo = group is null ? null : RepoOf(group, project),
            };
            Db.Features.Add(feature);
            Db.SaveChanges();
            return feature;
        }

        public void Mark(Repo repo, RepoCleanupStatus status, Guid? featureId = null, string? error = null)
        {
            repo.CleanupStatus = status;
            repo.CleanupFeatureId = featureId;
            repo.CleanupError = error;
            repo.CleanupAt = Clock.UtcNow;
            Db.SaveChanges();
        }

        public Repo RepoOf(RepoGroup group, Project project) => Db.Repos.Single(r => r.RepoGroupId == group.Id && r.ProjectId == project.Id);

        public void Dispose()
        {
            Db.Dispose();
            Dir.Dispose();
        }
    }

    [Fact]
    public void PathOf_TildeGroupPath_ExpandsToTheHomeFolder()
    {
        var repo = new Repo { FolderName = "dungeons", RepoGroup = new RepoGroup { Path = "~/Source/repos" } };

        var path = WorkingCopyAllocator.PathOf(repo);

        Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Source", "repos", "dungeons"), path);
    }

    [Fact]
    public void FindGroup_CloneFails_SkipsThatGroupAndReportsWithoutThrowing()
    {
        using var w = new World();
        var missing = WorkingCopyAllocator.PathOf(w.RepoOf(w.GroupA, w.Api));
        w.Git.Missing.Add(missing);
        w.Git.FailClones = true;
        var report = new TickReport();

        var found = w.Availability().FindGroup([w.Api.Id], [], report);

        Assert.Equal(w.GroupB.Id, found!.Group.Id);
        Assert.Contains(report.Errors, e => e.Contains(missing));
    }

    [Fact]
    public void FindGroup_RelativeGroupPath_IsNeverClonedOrUsed()
    {
        using var w = new World();
        w.GroupA.Path = "Source/repos";
        w.Db.SaveChanges();
        w.Git.Missing.Add(Path.Combine("Source/repos", "api"));
        var report = new TickReport();

        var found = w.Availability().FindGroup([w.Api.Id], [], report);

        Assert.Equal(w.GroupB.Id, found!.Group.Id);
        Assert.Empty(w.Git.Clones);
        Assert.Contains(report.Errors, e => e.Contains("Source/repos"));
    }

    [Fact]
    public void FindGroup_AllReposOnBaseAndClean_ChoosesFirstGroup()
    {
        using var w = new World();

        var found = w.Availability().FindGroup([w.Api.Id], [w.Web.Id], new TickReport());

        Assert.Equal(w.GroupA.Id, found!.Group.Id);
        Assert.Equal(w.RepoOf(w.GroupA, w.Api).Id, found.Repos[w.Api.Id].Id);
        Assert.Equal(w.RepoOf(w.GroupA, w.Web).Id, found.Repos[w.Web.Id].Id);
    }

    [Fact]
    public void FindGroup_RepoNotOnBaseBranch_SkipsGroup()
    {
        using var w = new World();
        w.Git.Branches[Path.Combine("/a", "web")] = "someone/feature/x";
        var report = new TickReport();

        var found = w.Availability().FindGroup([w.Api.Id], [w.Web.Id], report);

        Assert.Equal(w.GroupB.Id, found!.Group.Id);
        Assert.Contains(Path.Combine("/a", "web"), report.OffBaseBranch);
    }

    [Fact]
    public void FindGroup_DirtyRepo_SkipsGroup()
    {
        using var w = new World();
        w.Git.Dirty.Add(Path.Combine("/a", "api"));
        var report = new TickReport();

        var found = w.Availability().FindGroup([w.Api.Id], [], report);

        Assert.Equal(w.GroupB.Id, found!.Group.Id);
        Assert.Contains(Path.Combine("/a", "api"), report.DirtyCopies);
    }

    [Fact]
    public void FindGroup_UnusedRepoInGroupBusy_GroupStillAvailable()
    {
        using var w = new World();
        w.Git.Branches[Path.Combine("/a", "other")] = "john/feature/other-work";
        w.Git.Dirty.Add(Path.Combine("/a", "other"));
        var workItem = new WorkItem { Name = "Busy", Number = 50, Status = WorkItemStatus.InProgress };
        w.Db.Features.Add(new Feature { Name = "Busy", Project = w.Other, WorkItem = workItem, Repo = w.RepoOf(w.GroupA, w.Other), Status = FeatureStatus.Research });
        w.Db.SaveChanges();

        var found = w.Availability().FindGroup([w.Api.Id], [], new TickReport());

        Assert.Equal(w.GroupA.Id, found!.Group.Id);
    }

    [Fact]
    public void FindGroup_RepoHeldByOpenFeature_SkipsGroup()
    {
        using var w = new World();
        var workItem = new WorkItem { Name = "Holder", Number = 51, Status = WorkItemStatus.InProgress };
        w.Db.Features.Add(new Feature { Name = "Holder", Project = w.Api, WorkItem = workItem, Repo = w.RepoOf(w.GroupA, w.Api), Status = FeatureStatus.Discovery });
        w.Db.SaveChanges();

        var found = w.Availability().FindGroup([w.Api.Id], [], new TickReport());

        Assert.Equal(w.GroupB.Id, found!.Group.Id);
    }

    [Fact]
    public void FindGroup_NoneAvailable_ReturnsNull()
    {
        using var w = new World();
        w.Git.Dirty.Add(Path.Combine("/a", "api"));
        w.Git.Dirty.Add(Path.Combine("/b", "api"));

        Assert.Null(w.Availability().FindGroup([w.Api.Id], [], new TickReport()));
    }

    [Fact]
    public void FindGroup_ConfiguredBaseBranch_IsRequired()
    {
        using var w = new World();
        w.Git.Branches[Path.Combine("/a", "api")] = "main";
        w.Git.Branches[Path.Combine("/b", "api")] = "develop";

        var found = w.Availability("develop").FindGroup([w.Api.Id], [], new TickReport());

        Assert.Equal(w.GroupB.Id, found!.Group.Id);
    }

    [Fact]
    public void ResetReleasedCopies_CompletedFeatureBranchClean_ChecksOutBase()
    {
        using var w = new World();
        var workItem = new WorkItem { Name = "Done", Number = 52, Status = WorkItemStatus.Complete };
        w.Db.Features.Add(new Feature { Name = "Done", Project = w.Api, WorkItem = workItem, Repo = w.RepoOf(w.GroupA, w.Api), Status = FeatureStatus.Complete, Branch = "john/feature/wi-52" });
        w.Db.SaveChanges();
        w.Git.Branches[Path.Combine("/a", "api")] = "john/feature/wi-52";

        w.Availability().ResetReleasedCopies(new TickReport());

        Assert.Equal([(Path.Combine("/a", "api"), "main")], w.Git.Checkouts);
    }

    [Fact]
    public void ResetReleasedCopies_CopyOnAnotherBranchOrDirty_IsLeftAlone()
    {
        using var w = new World();
        var workItem = new WorkItem { Name = "Done", Number = 53, Status = WorkItemStatus.Complete };
        w.Db.Features.Add(new Feature { Name = "Done", Project = w.Api, WorkItem = workItem, Repo = w.RepoOf(w.GroupA, w.Api), Status = FeatureStatus.Complete, Branch = "john/feature/wi-53" });
        w.Db.Features.Add(new Feature { Name = "Done2", Project = w.Web, WorkItem = workItem, Repo = w.RepoOf(w.GroupA, w.Web), Status = FeatureStatus.Canceled, Branch = "john/feature/wi-53" });
        w.Db.SaveChanges();
        w.Git.Branches[Path.Combine("/a", "api")] = "operator/experiment";
        w.Git.Branches[Path.Combine("/a", "web")] = "john/feature/wi-53";
        w.Git.Dirty.Add(Path.Combine("/a", "web"));

        w.Availability().ResetReleasedCopies(new TickReport());

        Assert.Empty(w.Git.Checkouts);
    }

    private static readonly Guid Waiting = Guid.NewGuid();

    private static List<CopyBlock> Reasons(TickReport report) => report.WaitReasons[Waiting];

    [Fact]
    public void FindGroup_RecordsOccupiedWithHolder()
    {
        using var w = new World();
        foreach (var group in new[] { w.GroupA, w.GroupB })
        {
            var item = new WorkItem { Name = "Holder", Number = group == w.GroupA ? 2 : 3, Status = WorkItemStatus.InProgress };
            w.Db.Features.Add(new Feature { Name = "CLI Logo", Project = w.Api, WorkItem = item, Repo = w.RepoOf(group, w.Api), Status = FeatureStatus.Implementation });
        }

        w.Db.SaveChanges();
        var report = new TickReport();

        Assert.Null(w.Availability().FindGroup([w.Api.Id], [], report, Waiting));

        var reason = Reasons(report).First(r => r.GroupName == "A");
        Assert.Equal(CopyBlockReason.Occupied, reason.Reason);
        Assert.Equal($"Api in A ({Path.Combine("/a", "api")}) is held by WI-2 CLI Logo (Implementation).", reason.Message);
    }

    [Fact]
    public void FindGroup_RecordsDirty()
    {
        using var w = new World();
        w.Git.Dirty.Add(Path.Combine("/a", "api"));
        w.Git.Dirty.Add(Path.Combine("/b", "api"));
        var report = new TickReport();

        Assert.Null(w.Availability().FindGroup([w.Api.Id], [], report, Waiting));

        Assert.All(Reasons(report), r => Assert.Equal(CopyBlockReason.Dirty, r.Reason));
        Assert.Contains(Reasons(report), r => r.Message == $"Api in A ({Path.Combine("/a", "api")}) has uncommitted changes.");
    }

    [Fact]
    public void FindGroup_RecordsOffBaseBranch()
    {
        using var w = new World();
        w.Git.Branches[Path.Combine("/a", "web")] = "feature/x";
        w.Git.Branches[Path.Combine("/b", "web")] = "feature/y";
        var report = new TickReport();

        Assert.Null(w.Availability().FindGroup([w.Api.Id], [w.Web.Id], report, Waiting));

        var reason = Reasons(report).Single(r => r.GroupName == "A");
        Assert.Equal(CopyBlockReason.OffBaseBranch, reason.Reason);
        Assert.Equal($"Web in A ({Path.Combine("/a", "web")}) is on feature/x, not main.", reason.Message);
    }

    [Fact]
    public void FindGroup_RecordsNoCopyInGroup()
    {
        using var w = new World();
        var lonely = new Project { Name = "Lonely", RemoteRepoUrl = "https://example.test/lonely" };
        w.Db.Projects.Add(lonely);
        w.Db.SaveChanges();
        var report = new TickReport();

        Assert.Null(w.Availability().FindGroup([lonely.Id], [], report, Waiting));

        Assert.All(Reasons(report), r => Assert.Equal(CopyBlockReason.NoCopyInGroup, r.Reason));
        Assert.Contains(Reasons(report), r => r.Message == "Repo Group A has no copy of Lonely.");
    }

    [Fact]
    public void FindGroup_Found_RecordsNoReasons()
    {
        using var w = new World();
        var report = new TickReport();

        Assert.NotNull(w.Availability().FindGroup([w.Api.Id], [], report, Waiting));

        Assert.False(report.WaitReasons.ContainsKey(Waiting));
    }

    [Fact]
    public void FindGroup_CleanupFailed_RefusesCopyWithStoredError()
    {
        using var w = new World();
        var repo = w.RepoOf(w.GroupA, w.Api);
        repo.CleanupStatus = RepoCleanupStatus.Failed;
        repo.CleanupError = "git pull --ff-only failed: could not read from remote";
        w.Db.SaveChanges();
        var calls = new CountingGit(w.Git);
        var report = new TickReport();

        var found = new RepoAvailability(w.Db, calls, "").FindGroup([w.Api.Id], [], report, Waiting);

        Assert.Equal(w.GroupB.Id, found!.Group.Id);
        Assert.DoesNotContain(Path.Combine("/a", "api"), calls.Paths);
        Assert.False(report.WaitReasons.ContainsKey(Waiting));
    }

    [Fact]
    public void FindGroup_CleanupFailed_ReasonCarriesStoredError()
    {
        using var w = new World();
        foreach (var group in new[] { w.GroupA, w.GroupB })
        {
            var repo = w.RepoOf(group, w.Api);
            repo.CleanupStatus = RepoCleanupStatus.Failed;
            repo.CleanupError = "could not read from remote";
        }

        w.Db.SaveChanges();
        var report = new TickReport();

        Assert.Null(w.Availability().FindGroup([w.Api.Id], [], report, Waiting));

        var reason = Reasons(report).Single(r => r.GroupName == "A");
        Assert.Equal(CopyBlockReason.CleanupFailed, reason.Reason);
        Assert.Contains("could not read from remote", reason.Message);
        Assert.Contains(Path.Combine("/a", "api"), reason.Message);
    }

    [Fact]
    public void FindGroup_CleanupPending_RefusesCopy()
    {
        using var w = new World();
        foreach (var group in new[] { w.GroupA, w.GroupB })
        {
            w.RepoOf(group, w.Api).CleanupStatus = RepoCleanupStatus.Pending;
        }

        w.Db.SaveChanges();
        var report = new TickReport();

        Assert.Null(w.Availability().FindGroup([w.Api.Id], [], report, Waiting));

        Assert.All(Reasons(report), r => Assert.Equal(CopyBlockReason.CleanupPending, r.Reason));
    }

    [Fact]
    public void FindGroup_CleanupFailed_StillRefusedAfterRestart()
    {
        using var w = new World();
        var repo = w.RepoOf(w.GroupA, w.Api);
        repo.CleanupStatus = RepoCleanupStatus.Failed;
        repo.CleanupError = "diverged";
        w.Db.SaveChanges();

        using var restarted = w.Dir.CreateContext();
        var found = new RepoAvailability(restarted, w.Git, "").FindGroup([w.Api.Id], [], new TickReport());

        Assert.Equal(w.GroupB.Id, found!.Group.Id);
    }

    /// <summary>Records which paths git was asked about, so a test can prove a refused copy was never touched.</summary>
    private sealed class CountingGit(FakeGitInspector inner) : IGitInspector
    {
        public List<string> Paths { get; } = [];

        private T Note<T>(string path, T value)
        {
            Paths.Add(path);
            return value;
        }

        public bool Exists(string path) => Note(path, inner.Exists(path));
        public bool IsDirty(string path) => Note(path, inner.IsDirty(path));
        public void Clone(string remote, string path) => Note(path, 0);
        public string? CurrentBranch(string path) => Note(path, inner.CurrentBranch(path));
        public string DefaultBranch(string path) => Note(path, inner.DefaultBranch(path));
        public GitSyncResult ResetToBase(string path, string baseBranch) => Note(path, inner.ResetToBase(path, baseBranch));
        public GitFastForwardResult FastForward(string path) => Note(path, inner.FastForward(path));
        public string? HeadCommit(string path) => Note(path, inner.HeadCommit(path));
        public GitPrepareResult PrepareBranch(string path, string branch, string commit) => Note(path, inner.PrepareBranch(path, branch, commit));
        public GitStatusSummary Status(string path) => Note(path, inner.Status(path));
        public int UnpushedCount(string path) => Note(path, inner.UnpushedCount(path));
        public bool HasRemote(string path) => Note(path, inner.HasRemote(path));
        public Core.Git.RemotesResult Remotes(string path) => Note(path, inner.Remotes(path));
        public GitResult AddAll(string path) => Note(path, inner.AddAll(path));
        public bool HasStagedChanges(string path) => Note(path, inner.HasStagedChanges(path));
        public GitResult Commit(string path, string message) => Note(path, inner.Commit(path, message));
        public GitResult PushWithUpstream(string path, string branch) => Note(path, inner.PushWithUpstream(path, branch));
    }

    [Fact]
    public void Holders_ListsWritersAndAllReaders()
    {
        using var w = new World();
        var writer = w.AddFeature(w.Api, w.GroupA, FeatureStatus.Implementation, 60, "john/feature/wi-60");
        foreach (var number in new[] { 61, 62 })
        {
            var reader = new WorkItem { Name = "Reader " + number, Number = number, Status = WorkItemStatus.InProgress };
            reader.Projects.Add(new WorkItemProject { Project = w.Web, Writes = false });
            w.AddFeature(w.Other, w.GroupA, FeatureStatus.Research, number, workItem: reader);
        }

        var holders = w.Availability().Holders(null);

        var api = Assert.Single(holders, h => h.RepoId == w.RepoOf(w.GroupA, w.Api).Id);
        Assert.Equal(CopyHolderKind.Writes, api.Kind);
        Assert.Equal(writer.Id, api.FeatureId);
        Assert.Equal("john/feature/wi-60", api.Branch);
        var web = holders.Where(h => h.RepoId == w.RepoOf(w.GroupA, w.Web).Id).ToList();
        Assert.Equal([61, 62], web.Select(h => h.Number).Order());
        Assert.All(web, h => Assert.Equal(CopyHolderKind.ReadOnly, h.Kind));
    }

    [Fact]
    public void Holders_OpenReviewRunInPrCopy_IsReviewHolderButNotOccupied()
    {
        using var w = new World();
        var prGroup = new RepoGroup { Name = "PR", Path = "/pr", ForPrs = true, SortOrder = 3 };
        var prRepo = new Repo { Project = w.Api, RepoGroup = prGroup, FolderName = "api" };
        w.Db.Repos.Add(prRepo);
        var feature = w.AddFeature(w.Api, null, FeatureStatus.Approval, 63);
        w.Db.AgentRuns.Add(new AgentRun { Kind = AgentRunKind.Review, FeatureId = feature.Id, Status = FeatureStatus.Approval, WorkingDirectory = Path.Combine("/pr", "api") });
        w.Db.SaveChanges();

        var availability = w.Availability();

        var holder = Assert.Single(availability.Holders(null));
        Assert.Equal(CopyHolderKind.Review, holder.Kind);
        Assert.Equal(prRepo.Id, holder.RepoId);
        Assert.Equal(feature.Id, holder.FeatureId);
        Assert.DoesNotContain(prRepo.Id, availability.OccupiedRepoIds(null));
    }

    [Fact]
    public void ResetReleasedCopies_Pending_ResetsAndClears()
    {
        using var w = new World();
        var feature = w.AddFeature(w.Api, null, FeatureStatus.Complete, 64, "john/feature/wi-64");
        var repo = w.RepoOf(w.GroupA, w.Api);
        w.Mark(repo, RepoCleanupStatus.Pending, feature.Id);
        w.Git.Branches[Path.Combine("/a", "api")] = "john/feature/wi-64";
        var report = new TickReport();

        w.Availability().ResetReleasedCopies(report);

        Assert.Equal([(Path.Combine("/a", "api"), "main")], w.Git.Resets);
        Assert.Equal(RepoCleanupStatus.None, w.Db.Repos.Single(r => r.Id == repo.Id).CleanupStatus);
        Assert.Null(w.Db.Repos.Single(r => r.Id == repo.Id).CleanupFeatureId);
        Assert.Contains(Path.Combine("/a", "api"), report.ResetCopies);
    }

    [Fact]
    public void ResetReleasedCopies_PullFails_MarksFailedWithRecovery()
    {
        using var w = new World();
        var repo = w.RepoOf(w.GroupA, w.Api);
        w.Mark(repo, RepoCleanupStatus.Pending);
        w.Git.ResetOutcomes[Path.Combine("/a", "api")] = GitSyncOutcome.PullFailed;
        var report = new TickReport();

        w.Availability().ResetReleasedCopies(report);

        var stored = w.Db.Repos.Single(r => r.Id == repo.Id);
        Assert.Equal(RepoCleanupStatus.Failed, stored.CleanupStatus);
        Assert.Contains("pull", stored.CleanupError);
        Assert.Contains("credentials", stored.CleanupError);
        var failure = Assert.Single(report.CleanupFailures);
        Assert.Equal(Path.Combine("/a", "api"), failure.Path);
        Assert.True(failure.Changed);
        Assert.Empty(report.Errors);
        Assert.Empty(report.ResetCopies);
    }

    [Fact]
    public void ResetReleasedCopies_OccupiedByOpenFeature_IsSkipped()
    {
        using var w = new World();
        var repo = w.RepoOf(w.GroupA, w.Api);
        w.Mark(repo, RepoCleanupStatus.Pending);
        w.AddFeature(w.Api, w.GroupA, FeatureStatus.Implementation, 65);

        w.Availability().ResetReleasedCopies(new TickReport());

        Assert.Empty(w.Git.Resets);
        Assert.Equal(RepoCleanupStatus.Pending, w.Db.Repos.Single(r => r.Id == repo.Id).CleanupStatus);
    }

    [Fact]
    public void ResetReleasedCopies_ReferenceOnlyReservation_IsSkipped()
    {
        using var w = new World();
        var repo = w.RepoOf(w.GroupA, w.Web);
        w.Mark(repo, RepoCleanupStatus.Pending);
        var reader = new WorkItem { Name = "Reader", Number = 66, Status = WorkItemStatus.InProgress };
        reader.Projects.Add(new WorkItemProject { Project = w.Web, Writes = false });
        w.AddFeature(w.Api, w.GroupA, FeatureStatus.Research, 66, workItem: reader);

        w.Availability().ResetReleasedCopies(new TickReport());

        Assert.DoesNotContain(w.Git.Resets, r => r.Path == Path.Combine("/a", "web"));
        Assert.Equal(RepoCleanupStatus.Pending, w.Db.Repos.Single(r => r.Id == repo.Id).CleanupStatus);
    }

    [Fact]
    public void ResetReleasedCopies_Dirty_MarksFailedWithoutGitChanges()
    {
        using var w = new World();
        var repo = w.RepoOf(w.GroupA, w.Api);
        w.Mark(repo, RepoCleanupStatus.Pending);
        w.Git.Dirty.Add(Path.Combine("/a", "api"));

        w.Availability().ResetReleasedCopies(new TickReport());

        Assert.Empty(w.Git.Resets);
        var stored = w.Db.Repos.Single(r => r.Id == repo.Id);
        Assert.Equal(RepoCleanupStatus.Failed, stored.CleanupStatus);
        Assert.Contains("commit or stash", stored.CleanupError);
    }

    [Fact]
    public void ResetReleasedCopies_PendingWithUnpushedFeatureCommits_MarksFailed()
    {
        using var w = new World();
        var feature = w.AddFeature(w.Api, null, FeatureStatus.Complete, 67, "john/feature/wi-67");
        var repo = w.RepoOf(w.GroupA, w.Api);
        w.Mark(repo, RepoCleanupStatus.Pending, feature.Id);
        w.Git.Branches[Path.Combine("/a", "api")] = "john/feature/wi-67";
        w.Git.Unpushed[Path.Combine("/a", "api")] = 2;

        w.Availability().ResetReleasedCopies(new TickReport());

        Assert.Empty(w.Git.Resets);
        var stored = w.Db.Repos.Single(r => r.Id == repo.Id);
        Assert.Equal(RepoCleanupStatus.Failed, stored.CleanupStatus);
        Assert.Contains("2 commit", stored.CleanupError);
        Assert.Contains("Make safe and release", stored.CleanupError);
    }

    /// <summary>PR #16 review S2: unreadable remotes are not "local-only"; the copy is held, not reset.</summary>
    [Fact]
    public void ResetReleasedCopies_PendingWithUnreadableRemotes_MarksFailed()
    {
        using var w = new World();
        var feature = w.AddFeature(w.Api, null, FeatureStatus.Complete, 69, "john/feature/wi-69");
        var repo = w.RepoOf(w.GroupA, w.Api);
        w.Mark(repo, RepoCleanupStatus.Pending, feature.Id);
        w.Git.Branches[Path.Combine("/a", "api")] = "john/feature/wi-69";
        w.Git.UnreadableRemotes.Add(Path.Combine("/a", "api"));

        w.Availability().ResetReleasedCopies(new TickReport());

        Assert.Empty(w.Git.Resets);
        var stored = w.Db.Repos.Single(r => r.Id == repo.Id);
        Assert.Equal(RepoCleanupStatus.Failed, stored.CleanupStatus);
        Assert.Contains("could not read the repository's remotes", stored.CleanupError);
    }

    [Fact]
    public void ResetReleasedCopies_LegacyCopyWithUnpushedCommits_StillRecycles()
    {
        using var w = new World();
        w.AddFeature(w.Api, w.GroupA, FeatureStatus.Complete, 68, "john/feature/wi-68");
        w.Git.Branches[Path.Combine("/a", "api")] = "john/feature/wi-68";
        w.Git.Unpushed[Path.Combine("/a", "api")] = 2;

        w.Availability().ResetReleasedCopies(new TickReport());

        Assert.Equal([(Path.Combine("/a", "api"), "main")], w.Git.Resets);
    }

    [Fact]
    public void ResetReleasedCopies_OnUnexpectedBranch_MarksFailed()
    {
        using var w = new World();
        var feature = w.AddFeature(w.Api, null, FeatureStatus.Complete, 69, "john/feature/wi-69");
        var repo = w.RepoOf(w.GroupA, w.Api);
        w.Mark(repo, RepoCleanupStatus.Pending, feature.Id);
        w.Git.Branches[Path.Combine("/a", "api")] = "operator/experiment";

        w.Availability().ResetReleasedCopies(new TickReport());

        Assert.Empty(w.Git.Resets);
        var stored = w.Db.Repos.Single(r => r.Id == repo.Id);
        Assert.Equal(RepoCleanupStatus.Failed, stored.CleanupStatus);
        Assert.Contains("operator/experiment", stored.CleanupError);
    }

    [Fact]
    public void ResetReleasedCopies_FailedWithinBackoff_NotRetried()
    {
        using var w = new World();
        var repo = w.RepoOf(w.GroupA, w.Api);
        w.Mark(repo, RepoCleanupStatus.Failed, error: "pull failed");
        w.Clock.Advance(TimeSpan.FromMinutes(9));

        w.Availability().ResetReleasedCopies(new TickReport());

        Assert.Empty(w.Git.Resets);
    }

    [Fact]
    public void ResetReleasedCopies_FailedAfterBackoff_Retried()
    {
        using var w = new World();
        var repo = w.RepoOf(w.GroupA, w.Api);
        w.Mark(repo, RepoCleanupStatus.Failed, error: "pull failed");
        w.Clock.Advance(RepoCleanup.RetryBackoff);
        var report = new TickReport();

        w.Availability().ResetReleasedCopies(report);

        Assert.Single(w.Git.Resets);
        Assert.Equal(RepoCleanupStatus.None, w.Db.Repos.Single(r => r.Id == repo.Id).CleanupStatus);
        Assert.Contains(Path.Combine("/a", "api"), report.RecoveredCopies);
    }

    [Fact]
    public void ResetReleasedCopies_ReleasedCompleteFeature_StillRecycles()
    {
        using var w = new World();
        var feature = w.AddFeature(w.Api, w.GroupA, FeatureStatus.Complete, 70, "john/feature/wi-70");
        var repo = w.RepoOf(w.GroupA, w.Api);
        w.Mark(repo, RepoCleanupStatus.Pending, feature.Id);
        feature.RepoId = null;
        w.Db.SaveChanges();
        w.Git.Branches[Path.Combine("/a", "api")] = "john/feature/wi-70";

        w.Availability().ResetReleasedCopies(new TickReport());

        Assert.Equal([(Path.Combine("/a", "api"), "main")], w.Git.Resets);
        Assert.Equal(RepoCleanupStatus.None, w.Db.Repos.Single(r => r.Id == repo.Id).CleanupStatus);
    }

    [Fact]
    public void ResetReleasedCopies_LegacyCopyNoState_UsesVerifiedReset()
    {
        using var w = new World();
        w.AddFeature(w.Api, w.GroupA, FeatureStatus.Complete, 71, "john/feature/wi-71");
        w.Git.Branches[Path.Combine("/a", "api")] = "john/feature/wi-71";
        w.Git.ResetOutcomes[Path.Combine("/a", "api")] = GitSyncOutcome.Diverged;
        var report = new TickReport();

        w.Availability().ResetReleasedCopies(report);

        Assert.Single(w.Git.Resets);
        var stored = w.Db.Repos.Single(r => r.Id == w.RepoOf(w.GroupA, w.Api).Id);
        Assert.Equal(RepoCleanupStatus.Failed, stored.CleanupStatus);
        Assert.Empty(report.ResetCopies);
        Assert.Single(report.CleanupFailures);
    }

    [Fact]
    public void ResetReleasedCopies_LegacyCheckoutFailsOnce_RecoversAfterBackoff()
    {
        using var w = new World();
        var feature = w.AddFeature(w.Api, w.GroupA, FeatureStatus.Complete, 72, "john/feature/wi-72");
        var path = Path.Combine("/a", "api");
        w.Git.Branches[path] = "john/feature/wi-72";
        w.Git.ResetOutcomes[path] = GitSyncOutcome.CheckoutFailed;
        w.Availability().ResetReleasedCopies(new TickReport());
        var failed = w.Db.Repos.Single(r => r.Id == w.RepoOf(w.GroupA, w.Api).Id);
        Assert.Equal(RepoCleanupStatus.Failed, failed.CleanupStatus);
        Assert.Equal(feature.Id, failed.CleanupFeatureId);

        w.Git.ResetOutcomes.Remove(path);
        w.Clock.Advance(RepoCleanup.RetryBackoff);
        var report = new TickReport();
        w.Availability().ResetReleasedCopies(report);

        Assert.Equal(2, w.Git.Resets.Count);
        Assert.Equal(RepoCleanupStatus.None, w.Db.Repos.Single(r => r.Id == failed.Id).CleanupStatus);
        Assert.Contains(path, report.RecoveredCopies);
    }
    private static void Lock(DevCraftDbContext db, RepoGroup group)
    {
        group.IsLocked = true;
        group.LockedAt = new DateTime(2026, 12, 11, 9, 0, 0, DateTimeKind.Utc);
        db.SaveChanges();
    }

    [Fact]
    public void FindGroupSkipsLockedGroup()
    {
        using var w = new World();
        Lock(w.Db, w.GroupA);

        var found = w.Availability().FindGroup([w.Api.Id], [], new TickReport());

        Assert.Equal(w.GroupB.Id, found!.Group.Id);
    }

    [Fact]
    public void FindGroupWithOnlyGroupIdLockedWaitsWithGroupLocked()
    {
        using var w = new World();
        var workItem = new WorkItem { Name = "Placed", Number = 7, Status = WorkItemStatus.InProgress, AutomationLevel = AutomationLevel.Full };
        workItem.Projects.Add(new WorkItemProject { Project = w.Api, Writes = true });
        workItem.Projects.Add(new WorkItemProject { Project = w.Web, Writes = true });
        w.AddFeature(w.Api, w.GroupA, FeatureStatus.Implementation, 7, "feature/a", workItem);
        var copyless = w.AddFeature(w.Web, null, FeatureStatus.Discovery, 7, null, workItem);
        Lock(w.Db, w.GroupA);
        var report = new TickReport();

        new WorkingCopyAllocator(w.Db, w.Git).Allocate(report);

        Assert.Null(w.Db.Features.Single(f => f.Id == copyless.Id).RepoId);
        var reason = Assert.Single(report.WaitReasons[workItem.Id]);
        Assert.Equal(CopyBlockReason.GroupLocked, reason.Reason);
        Assert.Equal(RepoGroupLock.LockedMessage("A"), reason.Message);
    }

    [Fact]
    public void UnlockRestoresEligibilityWithoutAssigning()
    {
        using var w = new World();
        Lock(w.Db, w.GroupA);
        Lock(w.Db, w.GroupB);
        var workItem = new WorkItem { Name = "Waiting", Number = 8, Status = WorkItemStatus.InProgress, AutomationLevel = AutomationLevel.Full };
        workItem.Projects.Add(new WorkItemProject { Project = w.Api, Writes = true });
        var feature = w.AddFeature(w.Api, null, FeatureStatus.Discovery, 8, null, workItem);
        new WorkingCopyAllocator(w.Db, w.Git).Allocate(new TickReport());
        Assert.Null(w.Db.Features.Single(f => f.Id == feature.Id).RepoId);

        w.GroupB.IsLocked = false;
        w.Db.SaveChanges();
        Assert.Null(w.Db.Features.Single(f => f.Id == feature.Id).RepoId);

        new WorkingCopyAllocator(w.Db, w.Git).Allocate(new TickReport());
        Assert.Equal(w.RepoOf(w.GroupB, w.Api).Id, w.Db.Features.Single(f => f.Id == feature.Id).RepoId);
    }

    [Fact]
    public void LockKeepsExistingAssignments()
    {
        using var w = new World();
        var holder = w.AddFeature(w.Api, w.GroupA, FeatureStatus.Implementation, 9, "feature/wi-9");
        var path = WorkingCopyAllocator.PathOf(w.RepoOf(w.GroupA, w.Api));
        w.Git.Branches[path] = "feature/wi-9";
        Lock(w.Db, w.GroupA);
        var report = new TickReport();

        w.Availability().ResetReleasedCopies(report);
        new WorkingCopyAllocator(w.Db, w.Git).Allocate(report);

        var stored = w.Db.Features.Single(f => f.Id == holder.Id);
        Assert.Equal(w.RepoOf(w.GroupA, w.Api).Id, stored.RepoId);
        Assert.Equal("feature/wi-9", stored.Branch);
        Assert.Equal(FeatureStatus.Implementation, stored.Status);
        Assert.Equal(RepoCleanupStatus.None, w.RepoOf(w.GroupA, w.Api).CleanupStatus);
        Assert.Empty(w.Git.Resets);
    }
}
