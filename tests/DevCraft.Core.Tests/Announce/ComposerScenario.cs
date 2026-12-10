using DevCraft.Core.Announce;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Tests.Announce;

/// <summary>Builds composer inputs from plain values (WI-140 Phase 5 tests).</summary>
public sealed class ComposerScenario
{
    public static readonly Guid WorkItem = Guid.NewGuid();

    private readonly List<AnnouncementEvent> _events = [];
    private readonly Dictionary<Guid, AnnouncementFeature> _features = [];

    public bool SlotsFull { get; set; }

    public AnnouncementChildren Children { get; set; } = new(0, 0, 1);

    public ComposerScenario Feature(Guid id, FeatureStatus? from, FeatureStatus to, NextActionResult? next = null, AnnounceOrigin origin = AnnounceOrigin.AgentReport, string? text = null, string name = "Login")
    {
        _events.Add(new AnnouncementEvent(Guid.NewGuid(), AnnouncementFact.StatusChange, WorkItem, id, DateTime.UtcNow, origin)
        {
            FeatureFrom = from,
            FeatureTo = to,
            AgentText = text,
        });
        Next(id, next ?? new NextActionResult(NextActionKind.Closed, null), name);
        return this;
    }

    public ComposerScenario Report(Guid id, AgentRunKind kind, FeatureStatus? status, AgentRunOutcome outcome = AgentRunOutcome.Completed, string? text = null, NextActionResult? next = null)
    {
        _events.Add(new AnnouncementEvent(Guid.NewGuid(), AnnouncementFact.ReportAccepted, WorkItem, kind is AgentRunKind.WorkInit or AgentRunKind.Import ? null : id, DateTime.UtcNow, AnnounceOrigin.AgentReport)
        {
            RunKind = kind,
            RunStatus = status,
            RunOutcome = outcome,
            AgentText = text,
        });
        if (kind is not (AgentRunKind.WorkInit or AgentRunKind.Import))
        {
            Next(id, next ?? new NextActionResult(NextActionKind.AwaitingRun, status), "Login");
        }

        return this;
    }

    public ComposerScenario WorkItemChange(WorkItemStatus? from, WorkItemStatus to, AnnounceOrigin origin = AnnounceOrigin.Rollup)
    {
        _events.Add(new AnnouncementEvent(Guid.NewGuid(), AnnouncementFact.StatusChange, WorkItem, null, DateTime.UtcNow, origin)
        {
            WorkItemFrom = from,
            WorkItemTo = to,
        });
        return this;
    }

    public ComposerScenario Escalated(Guid id)
    {
        _events.Add(new AnnouncementEvent(Guid.NewGuid(), AnnouncementFact.ResolverEscalated, WorkItem, id, DateTime.UtcNow, AnnounceOrigin.Automation) { EscalatedAt = DateTime.UtcNow });
        Next(id, new NextActionResult(NextActionKind.ResolverLimitReached, FeatureStatus.Blocked), "Login");
        return this;
    }

    private void Next(Guid id, NextActionResult next, string name) => _features[id] = new AnnouncementFeature(id, name, next);

    public string Compose(bool nameFeatures = false) =>
        AnnouncementComposer.Compose(new AnnouncementInput(123, "Feature - Login API", _events, _features, SlotsFull, Children, nameFeatures));
}
