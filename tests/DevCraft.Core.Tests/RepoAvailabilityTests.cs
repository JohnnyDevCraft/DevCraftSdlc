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

        public RepoAvailability Availability(string baseBranch = "") => new(Db, Git, baseBranch);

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
        public GitStatusSummary Status(string path) => Note(path, inner.Status(path));
        public int UnpushedCount(string path) => Note(path, inner.UnpushedCount(path));
        public bool HasRemote(string path) => Note(path, inner.HasRemote(path));
        public GitResult AddAll(string path) => Note(path, inner.AddAll(path));
        public bool HasStagedChanges(string path) => Note(path, inner.HasStagedChanges(path));
        public GitResult Commit(string path, string message) => Note(path, inner.Commit(path, message));
        public GitResult PushWithUpstream(string path, string branch) => Note(path, inner.PushWithUpstream(path, branch));
    }
}
