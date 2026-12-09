using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Retrieval;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Tests.Automation;

/// <summary>WI-132 TEST-163 to TEST-169, R4.7-R4.10, D2, D5: completion is validated against what a run acknowledged.</summary>
public sealed class CompletionValidatorTests : IDisposable
{
    private readonly TestDirectory _directory = new();
    private readonly DevCraftDbContext _db;
    private readonly FakeClock _clock = new();

    public CompletionValidatorTests() => _db = _directory.CreateContext();

    public void Dispose()
    {
        _db.Dispose();
        _directory.Dispose();
    }

    private Feature Feature(FeatureStatus status = FeatureStatus.Research)
    {
        var (_, _, feature) = Seed.Feature(_db, status);
        _db.FeatureDocs.Add(new FeatureDoc { FeatureId = feature.Id, Type = FileType.Spec, Contents = "# Spec" });
        _db.FeatureDocs.Add(new FeatureDoc { FeatureId = feature.Id, Type = FileType.Research, Contents = "# Research" });
        _db.SaveChanges();
        return feature;
    }

    private AgentRun Run(Feature feature, AgentRunKind kind = AgentRunKind.StepAgent, bool validated = true, FeatureStatus? status = null)
    {
        var run = new AgentRun
        {
            Kind = kind, FeatureId = feature.Id, Status = status ?? feature.Status, Iteration = feature.Iteration,
            StartedAt = _clock.UtcNow, ManifestRequestedAt = validated ? _clock.UtcNow : null,
        };
        _db.AgentRuns.Add(run);
        _db.SaveChanges();
        return run;
    }

    private IReadOnlyList<FeatureResourceSet.RequiredItem> Required(Feature feature, AgentRun run) =>
        FeatureResourceSet.Load(_db, feature.Id, run)!.Required();

    private void Acknowledge(AgentRun run, IEnumerable<FeatureResourceSet.RequiredItem> items)
    {
        foreach (var item in items)
        {
            _db.RunResources.Add(new RunResource { RunId = run.Id, ResourceId = item.Id, Revision = item.Revision, RetrievedAt = _clock.UtcNow, AcknowledgedAt = _clock.UtcNow });
        }

        _db.SaveChanges();
    }

    private AgentRunReporter Reporter => new(_db, _clock);

    private string SpecId(Feature feature) => _db.FeatureDocs.Single(d => d.FeatureId == feature.Id && d.Type == FileType.Spec).Id.ToString();

    private List<FeatureLog> Warnings(Feature feature) =>
        _db.FeatureLogs.Where(l => l.FeatureId == feature.Id && l.Content!.Contains(CompletionValidator.WarningMarker)).ToList();

    [Fact]
    public void ManagedRunRefusedWhileRequiredUnacknowledged()
    {
        var feature = Feature();
        var run = Run(feature);
        var required = Required(feature, run);
        var spec = required.Single(r => r.Id == SpecId(feature));
        Acknowledge(run, required.Where(r => r != spec));

        var refused = Reporter.Complete(run.Id, "done");

        Assert.False(refused.Ok);
        Assert.Contains(spec.Id, refused.Error);
        Assert.Contains(spec.Revision, refused.Error);
        Assert.Equal(FeatureStatus.Research, _db.Features.Single(f => f.Id == feature.Id).Status);
        Assert.False(_db.AgentRuns.Single(r => r.Id == run.Id).Reported);

        Acknowledge(run, [spec]);
        Assert.True(Reporter.Complete(run.Id, "done").Ok);
        Assert.Empty(Warnings(feature));
    }

    [Fact]
    public void RefusalListsAtMost20AndCountUnder5000Chars()
    {
        var feature = Feature();
        for (var i = 0; i < 60; i++)
        {
            _db.ProjectStandards.Add(new ProjectStandard { ProjectId = feature.ProjectId, Standard = new Standard { Name = $"Standard {i} " + new string('n', 150), Content = "s" + i } });
        }

        _db.SaveChanges();
        var run = Run(feature);
        var total = Required(feature, run).Count;

        var refused = Reporter.Complete(run.Id, "done");

        Assert.False(refused.Ok);
        Assert.True(refused.Error!.Length < 5_000, $"{refused.Error.Length} characters");
        Assert.Contains($"{total} required", refused.Error);
        Assert.Contains($"and {total - 20} more", refused.Error);
        Assert.Equal(20, Required(feature, run).Count(r => refused.Error.Contains(r.Id)));
    }

    [Fact]
    public void UnmanagedClientCompletesWithWarningEntry()
    {
        var feature = Feature();
        var run = Run(feature, validated: false);

        var result = Reporter.Complete(run.Id, "done");

        Assert.True(result.Ok);
        var warning = Assert.Single(Warnings(feature));
        Assert.Contains(run.Id.ToString(), warning.Content);
        Assert.Contains(SpecId(feature), warning.Content);
        Assert.Equal(LogResolution.DevCraft, warning.ResolvedBy);

        var manual = Feature();
        new FeatureWorkflow(_db, _clock).Advance(manual.Id, LogAuthor.Operator, "operator move");
        Assert.Empty(Warnings(manual));
    }

    [Fact]
    public void RetryKeepsUnchangedRevisionAcknowledgements()
    {
        var feature = Feature();
        var first = Run(feature);
        Acknowledge(first, Required(feature, first));
        first.EndedAt = _clock.UtcNow;
        first.Outcome = AgentRunOutcome.Failed;
        _db.SaveChanges();
        var retry = Run(feature);

        Assert.True(Reporter.Complete(retry.Id, "done").Ok);
    }

    [Fact]
    public void ChangedOrNewRequiredResourceNeedsNewAcknowledgement()
    {
        var feature = Feature();
        var first = Run(feature);
        Acknowledge(first, Required(feature, first));
        first.EndedAt = _clock.UtcNow;
        first.Outcome = AgentRunOutcome.Failed;
        _db.FeatureDocs.Single(d => d.FeatureId == feature.Id && d.Type == FileType.Spec).Contents = "# Spec, changed";
        var standard = new Standard { Name = "New standard", Content = "new" };
        _db.ProjectStandards.Add(new ProjectStandard { ProjectId = feature.ProjectId, Standard = standard });
        _db.SaveChanges();
        var retry = Run(feature);

        var refused = Reporter.Complete(retry.Id, "done");

        Assert.False(refused.Ok);
        Assert.Contains(SpecId(feature), refused.Error);
        Assert.Contains(ContentRevision.Of("# Spec, changed"), refused.Error);
        Assert.Contains(standard.Id.ToString(), refused.Error);
        var research = _db.FeatureDocs.Single(d => d.FeatureId == feature.Id && d.Type == FileType.Research).Id.ToString();
        Assert.DoesNotContain(research, refused.Error);
    }

    [Fact]
    public void RunOfAnotherStepOrIterationDoesNotCarryOver()
    {
        var feature = Feature();
        var other = Run(feature, status: FeatureStatus.Discovery);
        Acknowledge(other, Required(feature, Run(feature, validated: false)));
        other.EndedAt = _clock.UtcNow;
        _db.SaveChanges();
        var run = Run(feature);

        Assert.False(Reporter.Complete(run.Id, "done").Ok);
    }

    [Fact]
    public void ReviewAgentsDoNotShareAcknowledgementsButARetryDoes()
    {
        var feature = Feature(FeatureStatus.Approval);
        var system = new AgentSystem { Name = "Claude Code", Executable = "claude" };
        var model = new AgentSystemModel { Name = "sonnet", Value = "sonnet", AgentSystem = system };
        var code = new ReviewAgent { Name = "Code Review", System = system, Model = model };
        var security = new ReviewAgent { Name = "Security Review", System = system, Model = model };
        _db.ReviewAgents.AddRange(code, security);
        _db.SaveChanges();
        AgentRun Review(ReviewAgent agent)
        {
            var run = Run(feature, AgentRunKind.Review);
            run.ReviewAgentId = agent.Id;
            _db.SaveChanges();
            return run;
        }

        var codeRun = Review(code);
        Acknowledge(codeRun, Required(feature, codeRun));
        codeRun.EndedAt = _clock.UtcNow;
        codeRun.Reported = true;
        _db.SaveChanges();
        var securityRun = Review(security);
        var codeRetry = Review(code);
        var validator = new CompletionValidator(_db);

        Assert.DoesNotContain(codeRun.Id, validator.CarryOverRuns(securityRun));
        Assert.NotEmpty(validator.Missing(securityRun));
        Assert.Contains(codeRun.Id, validator.CarryOverRuns(codeRetry));
        Assert.Empty(validator.Missing(codeRetry));
    }

    [Fact]
    public void ReviewRunRefusedOnceThenAcceptedWithWarning()
    {
        var feature = Feature(FeatureStatus.Approval);
        var run = Run(feature, AgentRunKind.Review);

        var first = Reporter.Comment(run.Id, "Looks fine.");

        Assert.False(first.Ok);
        Assert.Contains(SpecId(feature), first.Error);
        Assert.NotNull(_db.AgentRuns.Single(r => r.Id == run.Id).CompletionRefusedAt);
        Assert.DoesNotContain(_db.FeatureLogs.Where(l => l.FeatureId == feature.Id), l => l.Content == "Looks fine.");

        var second = Reporter.Comment(run.Id, "Could not read the Spec; reviewed the diff only.");

        Assert.True(second.Ok);
        Assert.True(_db.AgentRuns.Single(r => r.Id == run.Id).Reported);
        Assert.Single(Warnings(feature));
    }

    [Fact]
    public void BlockAndFailNeverRefused()
    {
        var feature = Feature();
        Assert.True(Reporter.Block(Run(feature).Id, "cannot read the Spec").Ok);

        // Feature runs have no reporter Fail: the engine records their failure when the process exits, with no check.
        var second = Feature();
        var blocked = Feature(FeatureStatus.Blocked);
        Assert.True(Reporter.Comment(Run(blocked, AgentRunKind.Blocked).Id, "I could not resolve this; the operator must decide.").Ok);
        Assert.Empty(Warnings(feature).Concat(Warnings(second)).Concat(Warnings(blocked)));
    }
}
