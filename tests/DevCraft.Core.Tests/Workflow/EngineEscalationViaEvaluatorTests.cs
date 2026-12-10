using DevCraft.Core.Domain;

using Harness = DevCraft.Core.Tests.EngineHarness;

namespace DevCraft.Core.Tests.Workflow;

/// <summary>The engine still writes the resolver escalation once per block after the switch to the evaluator (WI-140 R4.3).</summary>
public class EngineEscalationViaEvaluatorTests
{
    [Fact]
    public async Task Engine_LimitReached_WritesEscalationOnce()
    {
        using var h = new Harness();
        h.Options.MaxBlockResolutionAttempts = 1;
        h.AddAgent(FeatureStatus.Blocked);
        var feature = h.AddFeature(FeatureStatus.Blocked, AutomationLevel.Full);
        feature.ResolutionAttempts = 1;
        h.Context.FeatureLogs.Add(new FeatureLog { FeatureId = feature.Id, Type = LogType.Block, Status = FeatureStatus.Research, Content = "Which database?", LogDate = h.Clock.UtcNow });
        h.Context.SaveChanges();

        h.Clock.Advance(TimeSpan.FromMinutes(1));
        await h.Engine().TickAsync();
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        await h.Engine().TickAsync();

        var escalations = h.Context.FeatureLogs.Where(l => l.FeatureId == feature.Id).AsEnumerable()
            .Count(l => l.Content?.StartsWith("Automatic resolution stopped", StringComparison.Ordinal) == true);
        Assert.Equal(1, escalations);
        Assert.NotNull(h.Context.Features.Single(f => f.Id == feature.Id).ResolutionEscalatedAt);
        Assert.Equal(0, h.Context.AgentRuns.Count(r => r.Kind == AgentRunKind.Blocked));
    }
}
