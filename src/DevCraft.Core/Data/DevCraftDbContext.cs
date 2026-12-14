using DevCraft.Core.Domain;
using DevCraft.Core.Domain.ManagerSync;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Data;

public partial class DevCraftDbContext(DbContextOptions<DevCraftDbContext> options) : DbContext(options)
{
    /// <summary>Longest Manager origin stored; short enough for a unique index on every provider.</summary>
    public const int OriginMaxLength = 512;

    public DbSet<WorkItem> WorkItems => Set<WorkItem>();
    public DbSet<WorkItemProject> WorkItemProjects => Set<WorkItemProject>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<RepoGroup> RepoGroups => Set<RepoGroup>();
    public DbSet<Repo> Repos => Set<Repo>();
    public DbSet<Feature> Features => Set<Feature>();
    public DbSet<FeatureDoc> FeatureDocs => Set<FeatureDoc>();
    public DbSet<FeatureLog> FeatureLogs => Set<FeatureLog>();
    public DbSet<Person> People => Set<Person>();
    public DbSet<SALogEntry> SALogEntries => Set<SALogEntry>();
    public DbSet<LogSummary> LogSummaries => Set<LogSummary>();
    public DbSet<Skill> Skills => Set<Skill>();
    public DbSet<Standard> Standards => Set<Standard>();
    public DbSet<Architecture> Architectures => Set<Architecture>();
    public DbSet<Governance> Governance => Set<Governance>();
    public DbSet<ProjectTemplate> ProjectTemplates => Set<ProjectTemplate>();
    public DbSet<ProjectStandard> ProjectStandards => Set<ProjectStandard>();
    public DbSet<ProjectArchitecture> ProjectArchitectures => Set<ProjectArchitecture>();
    public DbSet<ProjectGovernance> ProjectGovernance => Set<ProjectGovernance>();
    public DbSet<AgentSystem> AgentSystems => Set<AgentSystem>();
    public DbSet<AgentSystemModel> AgentSystemModels => Set<AgentSystemModel>();
    public DbSet<AgentThinkingLevel> AgentThinkingLevels => Set<AgentThinkingLevel>();
    public DbSet<Agent> Agents => Set<Agent>();
    public DbSet<ReviewAgent> ReviewAgents => Set<ReviewAgent>();
    public DbSet<AgentSkill> AgentSkills => Set<AgentSkill>();
    public DbSet<AgentGovernance> AgentGovernance => Set<AgentGovernance>();
    public DbSet<ReviewAgentSkill> ReviewAgentSkills => Set<ReviewAgentSkill>();
    public DbSet<ReviewAgentGovernance> ReviewAgentGovernance => Set<ReviewAgentGovernance>();
    public DbSet<AgentRun> AgentRuns => Set<AgentRun>();
    public DbSet<RunResource> RunResources => Set<RunResource>();
    public DbSet<FeatureMergeState> FeatureMergeStates => Set<FeatureMergeState>();
    public DbSet<ValidationCommand> ValidationCommands => Set<ValidationCommand>();
    public DbSet<TrelloWatcher> TrelloWatchers => Set<TrelloWatcher>();
    public DbSet<TrelloCardFailure> TrelloCardFailures => Set<TrelloCardFailure>();
    public DbSet<SchemaInfo> SchemaInfo => Set<SchemaInfo>();
    public DbSet<ManagerSyncSettings> ManagerSyncSettings => Set<ManagerSyncSettings>();
    public DbSet<ManagerSyncState> ManagerSyncStates => Set<ManagerSyncState>();
    public DbSet<ManagerSyncRecord> ManagerSyncRecords => Set<ManagerSyncRecord>();
    public DbSet<RemovedWorkItemProjectLink> RemovedWorkItemProjectLinks => Set<RemovedWorkItemProjectLink>();
    public DbSet<ManagerDirectiveJournalEntry> ManagerDirectiveJournal => Set<ManagerDirectiveJournalEntry>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<WorkItemSystem>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<WorkItemStatus>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<FileType>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<FeatureStatus>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<LogType>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<LogContext>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<SummaryType>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<AutomationLevel>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<AgentRunKind>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<AgentRunOutcome>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<AgentRunEndReason>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<RepoCleanupStatus>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<LocalMergeStatus>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<AutoMergeStatus>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<MergeRequestOutcome>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<ReviewVerdict>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<AgentRole>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<ValidationCommandKind>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<ValidationCommandResult>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<ProjectLinkSource>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<ManagerSyncConnectionStatus>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<ManagerSyncEntityType>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<ManagerHoldKind>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<ManagerCycleOutcome>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<ManagerDirectiveState>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<ManagerDirectiveOutcome>().HaveConversion<string>().HaveMaxLength(32);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WorkItem>(entity =>
        {
            entity.HasIndex(w => w.Number).IsUnique();
            entity.Property(w => w.Name).HasMaxLength(400);
            entity.Ignore(w => w.DisplayNumber);
            entity.Ignore(w => w.TitleId);
            entity.HasMany(w => w.Projects).WithOne(p => p.WorkItem).HasForeignKey(p => p.WorkItemId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(w => w.Features).WithOne(f => f.WorkItem).HasForeignKey(f => f.WorkItemId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<WorkItemProject>(entity =>
        {
            entity.HasOne(p => p.Project).WithMany().HasForeignKey(p => p.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<TrelloCardFailure>(entity =>
        {
            entity.Property(f => f.CardId).HasMaxLength(64);
            entity.HasIndex(f => new { f.WatcherId, f.CardId }).IsUnique();
        });

        modelBuilder.Entity<Project>(entity =>
        {
            entity.Property(p => p.Name).HasMaxLength(400);
            entity.HasMany(p => p.Repos).WithOne(r => r.Project).HasForeignKey(r => r.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RepoGroup>()
            .HasMany(g => g.Repos).WithOne(r => r.RepoGroup).HasForeignKey(r => r.RepoGroupId).OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<Feature>(entity =>
        {
            entity.Property(f => f.Name).HasMaxLength(400);
            entity.HasOne(f => f.Repo).WithMany().HasForeignKey(f => f.RepoId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(f => f.Project).WithMany().HasForeignKey(f => f.ProjectId).OnDelete(DeleteBehavior.Restrict);
            entity.HasMany(f => f.Docs).WithOne(d => d.Feature).HasForeignKey(d => d.FeatureId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(f => f.Logs).WithOne(l => l.Feature).HasForeignKey(l => l.FeatureId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(f => f.Status);
        });

        modelBuilder.Entity<FeatureLog>(entity =>
        {
            entity.HasOne(l => l.Agent).WithMany().HasForeignKey(l => l.AgentId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(l => l.ReviewAgent).WithMany().HasForeignKey(l => l.ReviewAgentId).OnDelete(DeleteBehavior.SetNull);
            entity.Property(l => l.AgentProcessId).HasMaxLength(64);
            entity.Property(l => l.Origin).HasMaxLength(32);
            entity.Property(l => l.ResolvedBy).HasMaxLength(32);
            entity.HasIndex(l => new { l.FeatureId, l.Sequence }).IsUnique().HasDatabaseName(SchemaV13.SequenceIndex);
            entity.HasIndex(l => new { l.FeatureId, l.ResolvedAt }).HasDatabaseName(SchemaV13.ResolvedIndex);
        });

        modelBuilder.Entity<SALogEntry>()
            .HasOne(e => e.Summary).WithMany().HasForeignKey(e => e.SummaryId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<LogSummary>()
            .HasOne(s => s.Summary).WithMany().HasForeignKey(s => s.SummaryId).OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Skill>().ToTable("Skills");
        modelBuilder.Entity<Standard>().ToTable("Standards");
        modelBuilder.Entity<Architecture>().ToTable("Architectures");
        modelBuilder.Entity<Governance>().ToTable("Governance");
        modelBuilder.Entity<ProjectTemplate>().ToTable("ProjectTemplates");

        modelBuilder.Entity<ProjectStandard>()
            .HasOne(l => l.Project).WithMany(p => p.LinkedStandards).HasForeignKey(l => l.ProjectId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<ProjectArchitecture>()
            .HasOne(l => l.Project).WithMany(p => p.LinkedArchitectures).HasForeignKey(l => l.ProjectId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<ProjectGovernance>()
            .HasOne(l => l.Project).WithMany(p => p.LinkedGovernance).HasForeignKey(l => l.ProjectId).OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<AgentSystem>(entity =>
        {
            entity.HasMany(s => s.Models).WithOne(m => m.AgentSystem).HasForeignKey(m => m.AgentSystemId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(s => s.ThinkingLevels).WithOne(t => t.AgentSystem).HasForeignKey(t => t.AgentSystemId).OnDelete(DeleteBehavior.Cascade);
        });

        ConfigureAgent<Agent>(modelBuilder, "Agents");
        ConfigureAgent<ReviewAgent>(modelBuilder, "ReviewAgents");

        modelBuilder.Entity<Agent>()
            .HasMany(a => a.Skills).WithOne(s => s.Agent).HasForeignKey(s => s.AgentId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<Agent>()
            .HasMany(a => a.GovernanceItems).WithOne(g => g.Agent).HasForeignKey(g => g.AgentId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<ReviewAgent>()
            .HasMany(a => a.Skills).WithOne(s => s.ReviewAgent).HasForeignKey(s => s.ReviewAgentId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<ReviewAgent>()
            .HasMany(a => a.GovernanceItems).WithOne(g => g.ReviewAgent).HasForeignKey(g => g.ReviewAgentId).OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<AgentRun>(entity =>
        {
            entity.HasOne(r => r.Feature).WithMany().HasForeignKey(r => r.FeatureId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(r => r.WorkItem).WithMany().HasForeignKey(r => r.WorkItemId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(r => r.Agent).WithMany().HasForeignKey(r => r.AgentId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(r => r.ReviewAgent).WithMany().HasForeignKey(r => r.ReviewAgentId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(r => r.EndedAt);
        });

        modelBuilder.Entity<RunResource>(entity =>
        {
            entity.HasOne(r => r.Run).WithMany().HasForeignKey(r => r.RunId).OnDelete(DeleteBehavior.Cascade);
            entity.Property(r => r.ResourceId).HasMaxLength(200);
            entity.Property(r => r.Revision).HasMaxLength(64);
            entity.HasIndex(r => new { r.RunId, r.ResourceId, r.Revision }).IsUnique();
        });

        modelBuilder.Entity<FeatureMergeState>(entity =>
        {
            entity.HasKey(s => s.FeatureId);
            entity.HasOne(s => s.Feature).WithOne().HasForeignKey<FeatureMergeState>(s => s.FeatureId).OnDelete(DeleteBehavior.Cascade);
            entity.Property(s => s.ReasonCode).HasMaxLength(64);
            entity.Property(s => s.HeadCommit).HasMaxLength(64);
            entity.Property(s => s.BaseCommit).HasMaxLength(64);
            entity.Property(s => s.ExpectedHead).HasMaxLength(64);
            entity.Property(s => s.ValidatedHead).HasMaxLength(64);
            entity.Property(s => s.ValidatedBase).HasMaxLength(64);
            entity.Property(s => s.ValidatedTree).HasMaxLength(64);
        });

        modelBuilder.Entity<RemovedWorkItemProjectLink>(entity =>
        {
            entity.HasKey(l => l.LinkId);
            entity.Property(l => l.LinkId).ValueGeneratedNever();
            entity.HasIndex(l => new { l.WorkItemId, l.ProjectId }).IsUnique();
            entity.HasOne<WorkItem>().WithMany().HasForeignKey(l => l.WorkItemId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Project>().WithMany().HasForeignKey(l => l.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ValidationCommand>(entity =>
        {
            entity.HasOne(c => c.Run).WithMany().HasForeignKey(c => c.RunId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(c => c.RunId);
        });

        modelBuilder.Entity<SchemaInfo>().Property(s => s.Id).ValueGeneratedNever();

        modelBuilder.Entity<TrelloWatcher>(entity =>
        {
            entity.Property(w => w.BoardId).HasMaxLength(64);
            entity.Property(w => w.IntakeListId).HasMaxLength(64);
            entity.Property(w => w.ImportedListId).HasMaxLength(64);
            entity.Property(w => w.BoardName).HasMaxLength(400);
            entity.Property(w => w.IntakeListName).HasMaxLength(400);
            entity.Property(w => w.ImportedListName).HasMaxLength(400);
        });

        ConfigureManagerSync(modelBuilder);
    }

    /// <summary>Schema version 10: Manager settings, state, sync records and the directive journal (WI-128).</summary>
    private static void ConfigureManagerSync(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ManagerSyncSettings>(entity =>
        {
            entity.Property(s => s.Id).ValueGeneratedNever();
            entity.Property(s => s.CustomOrigin).HasMaxLength(OriginMaxLength);
            entity.Property(s => s.ClientIdOverride).HasMaxLength(255);
            entity.Property(s => s.InstallationName).HasMaxLength(255);
        });

        modelBuilder.Entity<ManagerSyncState>(entity =>
        {
            entity.Property(s => s.Id).ValueGeneratedNever();
            entity.Property(s => s.Origin).HasMaxLength(OriginMaxLength);
            entity.Property(s => s.DiscoveredClientId).HasMaxLength(255);
            entity.Property(s => s.TokenUrl).HasMaxLength(ManagerSyncState.TokenUrlMaxLength);
            entity.Property(s => s.ProtocolVersion).HasMaxLength(32);
        });

        modelBuilder.Entity<ManagerSyncRecord>(entity =>
        {
            entity.Property(r => r.DtoHash).HasMaxLength(64);
            entity.HasIndex(r => new { r.EntityType, r.SourceId }).IsUnique();
        });

        modelBuilder.Entity<ManagerDirectiveJournalEntry>(entity =>
        {
            entity.ToTable("ManagerDirectiveJournal");
            entity.Property(j => j.DirectiveId).HasMaxLength(64);
            entity.Property(j => j.Origin).HasMaxLength(OriginMaxLength);
            entity.Property(j => j.Type).HasMaxLength(64);
            entity.Property(j => j.TargetType).HasMaxLength(32);
            entity.HasIndex(j => new { j.Origin, j.DirectiveId }).IsUnique();
            entity.HasIndex(j => j.State);
        });
    }

    private static void ConfigureAgent<T>(ModelBuilder modelBuilder, string table)
        where T : AgentBase
    {
        modelBuilder.Entity<T>(entity =>
        {
            entity.ToTable(table);
            entity.HasOne(a => a.System).WithMany().HasForeignKey(a => a.SystemId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(a => a.Model).WithMany().HasForeignKey(a => a.ModelId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(a => a.ThinkingLevel).WithMany().HasForeignKey(a => a.ThinkingLevelId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(a => a.Project).WithMany().HasForeignKey(a => a.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
