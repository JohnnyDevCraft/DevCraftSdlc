using System.Text.Json.Nodes;
using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Service.Tests.Fixtures;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service.Tests.Retrieval;

/// <summary>
/// WI-132 AC6, R1.3: every field and resource of the old <c>/context</c> response is still reachable through the
/// manifest, inline or by following references and chunks, including both of two same-named governance entries.
/// </summary>
[Collection("Service")]
public class ManifestContractInventoryTests(ServiceFactory factory) : IClassFixture<ServiceFactory>
{
    [Fact]
    public async Task EveryOldFieldAndResourceReachable()
    {
        var seeded = ManifestSeed.Full(factory);
        var logIds = RetrievalSeed.Logs(factory, seeded.FeatureId, RetrievalSeed.Comment("first"), RetrievalSeed.Comment("remote", origin: "Manager"));
        var runId = ManifestSeed.Run(factory, seeded.FeatureId, AgentRunKind.StepAgent, seeded.AgentId);
        var client = factory.Authorized();
        var reader = new ManifestReader(client);
        var source = factory.WithDb(db => db.Features.AsNoTracking().Include(f => f.WorkItem).Include(f => f.Project).Include(f => f.Docs).Single(f => f.Id == seeded.FeatureId));

        var manifest = await reader.GetAsync($"/api/features/{seeded.FeatureId}/context?runId={runId}");

        // feature (7)
        var feature = manifest["feature"]!;
        Assert.Equal(source.Id, feature["id"]!.GetValue<Guid>());
        Assert.Equal(source.Name, feature["name"]!.GetValue<string>());
        Assert.Equal(source.Description, await reader.FieldAsync(feature["description"]!));
        Assert.Equal(source.Status.ToString(), feature["status"]!.GetValue<string>());
        Assert.Equal(source.Branch, feature["branch"]?.GetValue<string>());
        Assert.Equal(source.PullRequestUrl, feature["pullRequestUrl"]?.GetValue<string>());
        Assert.True(feature.AsObject().ContainsKey("workingCopy"));

        // workItem (11)
        var wi = manifest["workItem"]!;
        Assert.Equal(source.WorkItem.Id, wi["id"]!.GetValue<Guid>());
        Assert.Equal(source.WorkItem.Number, wi["number"]!.GetValue<int>());
        Assert.Equal(source.WorkItem.TitleId, wi["titleId"]!.GetValue<string>());
        Assert.Equal(source.WorkItem.Name, wi["name"]!.GetValue<string>());
        Assert.Equal(source.WorkItem.Description, await reader.FieldAsync(wi["description"]!));
        Assert.Equal(source.WorkItem.RepoSteps, await reader.FieldAsync(wi["repoSteps"]!));
        Assert.Equal(source.WorkItem.AcceptanceCriteria, await reader.FieldAsync(wi["acceptanceCriteria"]!));
        Assert.Equal(source.WorkItem.System.ToString(), wi["system"]!.GetValue<string>());
        Assert.Equal(source.WorkItem.ExternalId, wi["externalId"]!.GetValue<string>());
        Assert.Equal(source.WorkItem.ExternalUrl, wi["externalUrl"]!.GetValue<string>());
        var dossier = Assert.Single(await reader.CollectionAsync(manifest, "workItemDocuments"));
        Assert.Equal(source.WorkItem.Dossier, await reader.TextAsync(dossier["url"]!.GetValue<string>()));

        // project (11)
        var project = manifest["project"]!;
        Assert.Equal(source.Project.Id, project["id"]!.GetValue<Guid>());
        Assert.Equal(source.Project.Name, project["name"]!.GetValue<string>());
        Assert.Equal(source.Project.Description, await reader.FieldAsync(project["description"]!));
        Assert.Equal(source.Project.RemoteRepoUrl, project["remoteRepoUrl"]!.GetValue<string>());
        var projectDocs = await reader.CollectionAsync(manifest, "projectDocuments");
        var expectedProjectDocs = new Dictionary<string, string?>
        {
            ["architecture"] = source.Project.Architecture, ["discovery"] = source.Project.Discovery, ["theme"] = source.Project.Theme,
            ["design"] = source.Project.Design, ["standards"] = source.Project.Standards, ["model"] = source.Project.Model,
            ["governance"] = source.Project.Governance,
        };
        foreach (var (field, value) in expectedProjectDocs)
        {
            var item = projectDocs.Single(d => d["id"]!.GetValue<string>() == $"project:{source.Project.Id}:{field}");
            Assert.Equal(value, await reader.TextAsync(item["url"]!.GetValue<string>()));
        }

        // docs
        var docs = await reader.CollectionAsync(manifest, "featureDocuments");
        foreach (var doc in source.Docs)
        {
            var item = docs.Single(d => d["id"]!.GetValue<string>() == doc.Id.ToString());
            Assert.Equal(doc.Contents, await reader.TextAsync(item["url"]!.GetValue<string>()));
        }

        // logs: every entry by ID through the index and single reads
        var index = await reader.GetAsync($"/api/features/{seeded.FeatureId}/logs");
        Assert.Equal(logIds.OrderBy(i => i), index["items"]!.AsArray().Select(i => i!["id"]!.GetValue<Guid>()).OrderBy(i => i));
        Assert.Equal("first", await reader.TextAsync($"/api/features/{seeded.FeatureId}/logs/{logIds[0]}"));
        Assert.Equal(RemoteInstructionText.Wrap("remote"), await reader.TextAsync($"/api/features/{seeded.FeatureId}/logs/{logIds[1]}"));

        // library
        var standards = await reader.CollectionAsync(manifest, "standards");
        Assert.Equal("Use nullable.", await reader.TextAsync(Assert.Single(standards)["url"]!.GetValue<string>()));
        var architectures = await reader.CollectionAsync(manifest, "architectures");
        Assert.Equal("Layers.", await reader.TextAsync(Assert.Single(architectures)["url"]!.GetValue<string>()));
        var governance = await reader.CollectionAsync(manifest, "governance");
        Assert.Equal(2, governance.Count);
        Assert.Single(governance.Select(g => g["name"]!.GetValue<string>()).Distinct());
        var texts = new List<string>();
        foreach (var g in governance)
        {
            texts.Add(await reader.TextAsync(g["url"]!.GetValue<string>()));
        }

        Assert.Equal(["Agent rule text, same name", "Project rule text"], texts.Order());
        var skills = await reader.CollectionAsync(manifest, "skills");
        Assert.Equal("Implement well.", await reader.TextAsync(Assert.Single(skills)["url"]!.GetValue<string>()));

        // otherFeatures
        var sibling = Assert.Single(manifest["siblings"]!.AsArray())!;
        Assert.StartsWith("Sibling ", sibling["name"]!.GetValue<string>());
        Assert.Equal("Discovery", sibling["status"]!.GetValue<string>());
        Assert.Equal(source.Project.Name, sibling["project"]!.GetValue<string>());
    }
}
