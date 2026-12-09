using DevCraft.Core.Domain;
using DevCraft.Service.Tests.Fixtures;

namespace DevCraft.Service.Tests.Retrieval;

/// <summary>WI-132 AC7, R1.9: review, blocked, step and no-run requests each get the right agent's skills and governance.</summary>
[Collection("Service")]
public class ManifestLibrarySelectionTests(ServiceFactory factory) : IClassFixture<ServiceFactory>
{
    public enum Case { StepRun, ReviewRun, BlockedRun, NoRun }

    [Theory]
    [InlineData(Case.StepRun, "Impl skill", "Agent rule text, same name")]
    [InlineData(Case.ReviewRun, "Review skill", "Review rule")]
    [InlineData(Case.BlockedRun, "Blocked skill", null)]
    [InlineData(Case.NoRun, "Impl skill", "Agent rule text, same name")]
    public async Task RunSpecificSkillsAndGovernance(Case kind, string skillPrefix, string? agentRule)
    {
        var seeded = ManifestSeed.Full(factory);
        Guid? runId = kind switch
        {
            Case.StepRun => ManifestSeed.Run(factory, seeded.FeatureId, AgentRunKind.StepAgent, seeded.AgentId),
            Case.ReviewRun => ManifestSeed.Run(factory, seeded.FeatureId, AgentRunKind.Review, reviewAgentId: seeded.ReviewAgentId, status: FeatureStatus.Approval),
            Case.BlockedRun => ManifestSeed.Run(factory, seeded.FeatureId, AgentRunKind.Blocked, seeded.BlockedAgentId, status: FeatureStatus.Blocked),
            _ => null,
        };
        var reader = new ManifestReader(factory.Authorized());

        var manifest = await reader.GetAsync($"/api/features/{seeded.FeatureId}/context" + (runId is null ? "" : $"?runId={runId}"));

        var skill = Assert.Single(await reader.CollectionAsync(manifest, "skills"));
        Assert.StartsWith(skillPrefix, skill["name"]!.GetValue<string>());
        var governance = new List<string>();
        foreach (var g in await reader.CollectionAsync(manifest, "governance"))
        {
            governance.Add(await reader.TextAsync(g["url"]!.GetValue<string>()));
        }

        Assert.Contains("Project rule text", governance);
        Assert.Equal(agentRule is null ? 1 : 2, governance.Count);
        if (agentRule is not null)
        {
            Assert.Contains(agentRule, governance);
        }
    }
}
