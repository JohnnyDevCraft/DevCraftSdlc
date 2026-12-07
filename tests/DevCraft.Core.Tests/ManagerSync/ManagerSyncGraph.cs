using DevCraft.Core.Domain;
using DevCraft.Core.ManagerSync;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>
/// A fully populated entity graph for the allowlist and field rule tests (TEST-080, TEST-081): every field, sent or not,
/// carries a value, so a leak shows up as a property or a value in the JSON.
/// </summary>
internal sealed class ManagerSyncGraph
{
    public const string HomeFolder = "/Users/tester";
    public const string DataFolder = "/Users/tester/.DevCraft/data";

    public static readonly DateTime Moment = new(2026, 12, 1, 9, 48, 4, DateTimeKind.Unspecified);

    public ManagerSyncGraph()
    {
        Project = new Project
        {
            Name = "Shop",
            Description = "Online shop",
            Architecture = "arch-md",
            Discovery = "discovery-md",
            Theme = "theme-md",
            Design = "design-md",
            Standards = "standards-md",
            Model = "model-md",
            Governance = "governance-md",
            RemoteRepoUrl = "https://alice:s3cret@dev.azure.com/org/shop/_git/shop",
        };
        RepoGroup = new RepoGroup { Name = "Copies", Path = "/Users/tester/copies", ForPrs = true, SortOrder = 3 };
        Repo = new Repo
        {
            ProjectId = Project.Id,
            Project = Project,
            RepoGroupId = RepoGroup.Id,
            RepoGroup = RepoGroup,
            FolderName = "shop-1",
            Missing = true,
            CleanupStatus = RepoCleanupStatus.Failed,
            CleanupError = "git reset failed in /Users/tester/copies/shop-1 for https://bob:pw@github.com/o/r.git",
            CleanupAt = Moment,
            CleanupFeatureId = Guid.NewGuid(),
        };
        WorkItem = new WorkItem
        {
            Number = 12,
            Name = "Checkout",
            Description = "desc",
            RepoSteps = "steps",
            AcceptanceCriteria = "ac",
            Dossier = "SECRET-DOSSIER",
            System = WorkItemSystem.ADO,
            ExternalId = "ADO-1",
            ExternalUrl = "https://carol:pat@dev.azure.com/org/_workitems/1",
            DateCreated = Moment,
            Status = WorkItemStatus.InProgress,
            DateCompleted = Moment,
            AutomationLevel = AutomationLevel.Gated,
            LastError = "Init failed reading /Users/tester/.DevCraft/data/runs/1.log",
            LastErrorAt = Moment,
            LastErrorDismissedAt = Moment,
            InitPlan = "SECRET-INIT-PLAN",
        };
        Link = new WorkItemProject
        {
            WorkItemId = WorkItem.Id,
            WorkItem = WorkItem,
            ProjectId = Project.Id,
            Project = Project,
            Writes = true,
            AddedBy = ProjectLinkSource.Agent,
            ChangedByAgent = true,
        };
        Feature = new Feature
        {
            Name = "Checkout feature",
            Description = "feature desc",
            StartDate = Moment,
            CompleteDate = Moment,
            Status = FeatureStatus.Implementation,
            Branch = "feature/checkout",
            RepoId = Repo.Id,
            Repo = Repo,
            ProjectId = Project.Id,
            Project = Project,
            WorkItemId = WorkItem.Id,
            WorkItem = WorkItem,
            IsActive = true,
            RunRequested = true,
            PullRequestUrl = "https://dave:token@github.com/o/r/pull/7",
            StatusChangedAt = Moment,
        };
        Doc = new FeatureDoc
        {
            FeatureId = Feature.Id,
            Feature = Feature,
            Type = FileType.WorkItemDossier,
            FileName = "dossier.md",
            Contents = "Café ☕ dossier",
        };
        Log = new FeatureLog
        {
            FeatureId = Feature.Id,
            Feature = Feature,
            Type = LogType.Complete,
            Status = FeatureStatus.Implementation,
            Content = "done",
            LogDate = Moment,
            AgentProcessId = "pid-zq4242",
            AgentId = Guid.NewGuid(),
        };
    }

    public Project Project { get; }

    public RepoGroup RepoGroup { get; }

    public Repo Repo { get; }

    public WorkItem WorkItem { get; }

    public WorkItemProject Link { get; }

    public Feature Feature { get; }

    public FeatureDoc Doc { get; }

    public FeatureLog Log { get; }

    public static ManagerSyncMapper Mapper() => new(new ManagerErrorRedactor(HomeFolder, DataFolder));
}
