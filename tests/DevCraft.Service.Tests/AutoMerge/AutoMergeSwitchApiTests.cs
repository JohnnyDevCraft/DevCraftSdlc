using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Configuration;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow.AutoMerge;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests.AutoMerge;

/// <summary>
/// The two automatic merge switches (WI-145 R1 to R4, TEST-102 to TEST-106): off by default, one writer each, live without
/// a restart, and each real change leaves one audit entry.
/// </summary>
[Collection("Service")]
public sealed class AutoMergeSwitchApiTests : IDisposable
{
    private readonly ServiceFactory _factory = new();
    private readonly HttpClient _client;

    public AutoMergeSwitchApiTests() => _client = _factory.Authorized();

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    private Guid SeedProject(string name = "Switch") => _factory.WithDb(db =>
    {
        var project = new Project { Name = name, RemoteRepoUrl = "https://github.com/o/r" };
        db.Projects.Add(project);
        db.SaveChanges();
        return project.Id;
    });

    private bool ProjectSwitch(Guid id) => _factory.WithDb(db => db.Projects.Single(p => p.Id == id).AutoMerge);

    private bool StoredServiceSwitch() => AppConfigStore.Load(Path.Combine(_factory.Root, "AppConfig.json")).Automation.AutoMergeEnabled;

    private async Task<int> AuditCount(string contains)
    {
        var page = await _client.GetFromJsonAsync<JsonObject>("/api/service-log?contains=" + Uri.EscapeDataString(contains));
        return page!["total"]!.GetValue<int>();
    }

    [Fact]
    public async Task BothSwitchesAreOffByDefault()
    {
        var created = await (await _client.PostAsJsonAsync("/api/projects", new { name = "New", autoMerge = true })).Content.ReadFromJsonAsync<JsonObject>();
        var settings = await _client.GetFromJsonAsync<JsonObject>("/api/settings");

        Assert.False(created!["autoMerge"]!.GetValue<bool>());
        Assert.False(settings!["automation"]!["autoMergeEnabled"]!.GetValue<bool>());
    }

    [Fact]
    public async Task TheProjectSwitchHasItsOwnEndpoint()
    {
        var id = SeedProject();

        Assert.Equal(HttpStatusCode.OK, (await _client.PutAsJsonAsync($"/api/projects/{id}/auto-merge", new { enabled = true })).StatusCode);
        Assert.True(ProjectSwitch(id));
        Assert.Equal(HttpStatusCode.OK, (await _client.PutAsJsonAsync($"/api/projects/{id}/auto-merge", new { enabled = false })).StatusCode);
        Assert.False(ProjectSwitch(id));

        Assert.Equal(HttpStatusCode.NotFound, (await _client.PutAsJsonAsync($"/api/projects/{Guid.NewGuid()}/auto-merge", new { enabled = true })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PutAsJsonAsync($"/api/projects/{id}/auto-merge", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PutAsJsonAsync("/api/settings/auto-merge", new { })).StatusCode);
    }

    /// <summary>An older client that saves the whole Project, with or without the field, never changes the switch.</summary>
    [Fact]
    public async Task AGeneralProjectSaveKeepsTheSwitch()
    {
        var id = SeedProject();
        await _client.PutAsJsonAsync($"/api/projects/{id}/auto-merge", new { enabled = true });

        await _client.PutAsJsonAsync($"/api/projects/{id}", new { name = "Renamed", autoMerge = false });
        Assert.True(ProjectSwitch(id));
        await _client.PutAsJsonAsync($"/api/projects/{id}", new { name = "Renamed again" });
        Assert.True(ProjectSwitch(id));

        await _client.PutAsJsonAsync($"/api/projects/{id}/auto-merge", new { enabled = false });
        await _client.PutAsJsonAsync($"/api/projects/{id}", new { name = "Renamed", autoMerge = true });
        Assert.False(ProjectSwitch(id));
    }

    /// <summary>A stale settings save never turns the switch back, and the switch alone never asks for a restart.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AGeneralSettingsSaveKeepsTheSwitch(bool enabled)
    {
        var stale = (await _client.GetFromJsonAsync<JsonObject>("/api/settings"))!;
        stale["automation"]!["autoMergeEnabled"] = !enabled;
        await _client.PutAsJsonAsync("/api/settings/auto-merge", new { enabled });

        var saved = await (await _client.PutAsJsonAsync("/api/settings", stale)).Content.ReadFromJsonAsync<JsonObject>();

        Assert.False(saved!["restartRequired"]!.GetValue<bool>());
        Assert.Equal(enabled, StoredServiceSwitch());
        Assert.Equal(enabled, (await _client.GetFromJsonAsync<JsonObject>("/api/settings"))!["automation"]!["autoMergeEnabled"]!.GetValue<bool>());
    }

    [Fact]
    public async Task TheServiceSwitchIsLiveAndStored()
    {
        var switches = _factory.Services.GetRequiredService<IAutoMergeSwitch>();
        Assert.False(switches.Enabled);

        await _client.PutAsJsonAsync("/api/settings/auto-merge", new { enabled = true });
        Assert.True(switches.Enabled);
        Assert.True(StoredServiceSwitch());

        await _client.PutAsJsonAsync("/api/settings/auto-merge", new { enabled = false });
        Assert.False(switches.Enabled);
        Assert.False(StoredServiceSwitch());
    }

    /// <summary>Turning a switch on makes the Features it affects due at once; others keep their time.</summary>
    [Fact]
    public async Task TurningASwitchOnMakesAffectedFeaturesDue()
    {
        var later = DateTime.UtcNow.AddHours(1);
        var (first, second) = (SeedProject("One"), SeedProject("Two"));
        var features = _factory.WithDb(db =>
        {
            var ids = new List<Guid>();
            foreach (var (project, number) in new[] { (first, 11), (second, 12) })
            {
                var feature = new Feature
                {
                    Name = "F" + number, ProjectId = project, Status = FeatureStatus.Approval,
                    WorkItem = new WorkItem { Name = "W", Number = number },
                };
                db.Features.Add(feature);
                db.FeatureMergeStates.Add(new FeatureMergeState { Feature = feature, NextPollAt = later });
                ids.Add(feature.Id);
            }

            db.SaveChanges();
            return ids;
        });
        DateTime? Due(Guid id) => _factory.WithDb(db => db.FeatureMergeStates.Single(s => s.FeatureId == id).NextPollAt);

        await _client.PutAsJsonAsync($"/api/projects/{first}/auto-merge", new { enabled = true });
        Assert.Null(Due(features[0]));
        Assert.NotNull(Due(features[1]));

        await _client.PutAsJsonAsync("/api/settings/auto-merge", new { enabled = true });
        Assert.Null(Due(features[1]));
    }

    [Fact]
    public async Task EachRealChangeIsAuditedOnce()
    {
        var name = "Audited" + Guid.NewGuid().ToString("N")[..6];
        var id = SeedProject(name);

        await _client.PutAsJsonAsync($"/api/projects/{id}/auto-merge", new { enabled = true });
        await _client.PutAsJsonAsync($"/api/projects/{id}/auto-merge", new { enabled = true });
        await _client.PutAsJsonAsync("/api/settings/auto-merge", new { enabled = true });
        await _client.PutAsJsonAsync("/api/settings/auto-merge", new { enabled = true });

        Assert.Equal(1, await AuditCount($"Automatic merge for Project {name} changed from off to on"));
        Assert.Equal(1, await AuditCount("Automatic merge for the service changed from off to on"));
    }
}
