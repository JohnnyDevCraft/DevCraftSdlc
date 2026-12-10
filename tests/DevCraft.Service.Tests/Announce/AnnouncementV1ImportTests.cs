using DevCraft.Core.Announce;

namespace DevCraft.Service.Tests.Announce;

/// <summary>The v1 project import is history and speaks nothing (WI-140 Analysis A5, D7).</summary>
[Collection("Service")]
public sealed class AnnouncementV1ImportTests(ServiceFactory factory) : IClassFixture<ServiceFactory>
{
    private const string FeatureFolder = "55555555-5555-5555-5555-555555555555";

    [Fact]
    public async Task V1ProjectImport_PublishesNothing()
    {
        var profile = Path.Combine(factory.Root, "profile", ".DevCraft");
        var copy = Path.Combine(factory.Root, "Source", "work", "shop");
        Directory.CreateDirectory(copy);
        Directory.CreateDirectory(Path.Combine(profile, "features", FeatureFolder));
        File.WriteAllText(Path.Combine(profile, "features", "projects.json"), $$"""
            { "Projects": [ { "id": "shop-project", "name": "Shop", "repo-remote": "github.com/acme/shop",
              "working-copies": [ { "path": "{{copy.Replace("\\", "\\\\")}}" } ],
              "features": [ { "feature-name": "Cart", "folder-name": "{{FeatureFolder}}", "storage-type": "system-central", "status": "Planning" } ] } ] }
            """);
        File.WriteAllText(Path.Combine(profile, "features", FeatureFolder, "spec.md"), "# Cart\n\n## Overview\n\nA cart.\n");
        var client = factory.Authorized();
        using var recorder = new AnnouncementRecorder(factory);

        var response = await client.PostAsync("/api/projects/import-v1", null);

        response.EnsureSuccessStatusCode();
        Assert.Equal(1, factory.WithDb(db => db.Features.Count(f => f.Name == "Cart")));
        Assert.Empty(recorder.All());
    }
}
