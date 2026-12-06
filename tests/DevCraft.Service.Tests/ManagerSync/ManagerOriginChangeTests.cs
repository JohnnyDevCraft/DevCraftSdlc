using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>TEST-052 and TEST-053: a new Manager origin starts from nothing; other edits keep the connection (R3, A8, A16).</summary>
[Collection("Service")]
public class ManagerOriginChangeTests
{
    private const string OldOrigin = ManagerSyncDefaults.DefaultOrigin;
    private const string NewOrigin = "https://manager.example.com";

    [Fact]
    public async Task ClearsEverythingTiedToOldOrigin()
    {
        using var factory = new ServiceFactory();
        var client = factory.Authorized();
        var key = await Seed(factory, client);

        var response = await ManagerSettingsApiTests.Put(client, $$"""{"useDefaultOrigin":false,"customOrigin":"{{NewOrigin}}/","clientIdOverride":null}""");

        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.True(body!["originChanged"]!.GetValue<bool>());
        Assert.Null(body["settings"]!["clientIdOverride"]);
        Assert.DoesNotContain(ManagerSyncSecretNames.RefreshToken(key), factory.Secrets.Values.Keys);
        Assert.Contains("trello.token", factory.Secrets.Values.Keys);
        factory.WithDb(db =>
        {
            var state = db.ManagerSyncStates.Single();
            Assert.Equal(NewOrigin, state.Origin);
            Assert.Equal(ManagerSyncConnectionStatus.NotConnected, state.ConnectionStatus);
            Assert.Null(state.Epoch);
            Assert.Null(state.DiscoveredClientId);
            Assert.Null(state.TokenUrl);
            Assert.Null(state.Capabilities);
            Assert.Null(state.ProtocolVersion);
            Assert.Null(state.LastCapabilityCheckAt);
            Assert.Null(state.CapabilityWarning);
            Assert.Null(state.ClockOffsetMilliseconds);
            Assert.Null(state.Cursors);
            Assert.Null(state.LastPushAt);
            Assert.Null(state.LastPullAt);
            Assert.Null(state.NextAttemptAt);
            Assert.Null(state.LastError);
            Assert.Null(state.LastErrorAt);
            Assert.Equal(0, state.BackoffLevel);
            Assert.Equal(0, state.PendingDirectiveCount);
            Assert.False(state.ServerDirectivesEnabled);

            Assert.All(db.ManagerSyncRecords.ToList(), r => Assert.Null(r.AcknowledgedRevision));

            var journal = db.ManagerDirectiveJournal.ToDictionary(j => j.DirectiveId);
            Assert.Equal(ManagerDirectiveState.Abandoned, journal["applied-unreported"].State);
            Assert.Equal(ManagerDirectiveState.Abandoned, journal["acknowledged"].State);
            Assert.Equal(ManagerDirectiveState.Reported, journal["reported"].State);
            Assert.Equal(4, journal.Count);

            // Nothing is left that a flush or resume could carry to any origin, the new one included.
            Assert.Empty(db.ManagerDirectiveJournal.Where(j => j.State != ManagerDirectiveState.Reported && j.State != ManagerDirectiveState.Abandoned).ToList());
            return 0;
        });

        var status = await client.GetFromJsonAsync<JsonObject>("/api/manager/status");
        Assert.Equal("NotConnected", status!["status"]!.GetValue<string>());
        Assert.Equal(NewOrigin, status["effectiveOrigin"]!.GetValue<string>());
    }

    [Fact]
    public async Task SameOriginEditKeepsConnection()
    {
        using var factory = new ServiceFactory();
        var client = factory.Authorized();
        var key = await Seed(factory, client);
        var before = Snapshot(factory);

        var interval = await ManagerSettingsApiTests.Put(client, """{"intervalSeconds":300,"directivesEnabled":true,"installationName":"Renamed"}""");
        // Turning the default off with the same URL typed in keeps the effective origin.
        var sameUrl = await ManagerSettingsApiTests.Put(client, $$"""{"useDefaultOrigin":false,"customOrigin":"{{OldOrigin}}/"}""");

        interval.EnsureSuccessStatusCode();
        sameUrl.EnsureSuccessStatusCode();
        Assert.False((await interval.Content.ReadFromJsonAsync<JsonObject>())!["originChanged"]!.GetValue<bool>());
        Assert.False((await sameUrl.Content.ReadFromJsonAsync<JsonObject>())!["originChanged"]!.GetValue<bool>());
        Assert.Equal("stored-refresh-token", factory.Secrets.Values[ManagerSyncSecretNames.RefreshToken(key)]);
        Assert.Equal(before, Snapshot(factory));
        var settings = await client.GetFromJsonAsync<JsonObject>("/api/manager/settings");
        Assert.Equal("manual-client", settings!["clientIdOverride"]!.GetValue<string>());
    }

    [Fact]
    public async Task FailedTokenDeleteChangesNothing()
    {
        using var factory = new FailingSecretDeleteServiceFactory();
        var client = factory.Authorized();
        var key = await Seed(factory, client);
        var before = Snapshot(factory);
        var settingsBefore = await client.GetStringAsync("/api/manager/settings");

        var response = await ManagerSettingsApiTests.Put(client, $$"""{"useDefaultOrigin":false,"customOrigin":"{{NewOrigin}}"}""");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("keychain unavailable", (await response.Content.ReadFromJsonAsync<JsonObject>())!["error"]!.GetValue<string>());
        Assert.Equal(before, Snapshot(factory));
        Assert.Equal(settingsBefore, await client.GetStringAsync("/api/manager/settings"));
        Assert.Equal("stored-refresh-token", factory.Secrets.Values[ManagerSyncSecretNames.RefreshToken(key)]);
    }

    [Fact]
    public void RefreshTokenSecretNameIncludesTheInstallationKey()
    {
        var key = Guid.Parse("0F8FAD5B-D9CB-469F-A165-70867728950E");

        Assert.Equal("manager.refresh-token.0f8fad5b-d9cb-469f-a165-70867728950e", ManagerSyncSecretNames.RefreshToken(key));
    }

    /// <summary>A connected installation on the default origin with a token, cursors, acknowledged records and journal entries.</summary>
    private static async Task<Guid> Seed(ServiceFactory factory, HttpClient client)
    {
        (await ManagerSettingsApiTests.Put(client, """{"clientIdOverride":"manual-client"}""")).EnsureSuccessStatusCode();
        var settings = await client.GetFromJsonAsync<JsonObject>("/api/manager/settings");
        var key = Guid.Parse(settings!["installationKey"]!.GetValue<string>());
        factory.Secrets.Set(ManagerSyncSecretNames.RefreshToken(key), "stored-refresh-token");
        factory.Secrets.Set("trello.token", "unrelated");
        var now = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
        factory.WithDb(db =>
        {
            db.ManagerSyncStates.Add(new ManagerSyncState
            {
                Origin = OldOrigin,
                Epoch = Guid.NewGuid(),
                RevisionCounter = 42,
                ConnectionStatus = ManagerSyncConnectionStatus.Connected,
                LastPushAt = now,
                LastPullAt = now,
                NextAttemptAt = now.AddMinutes(1),
                LastError = "earlier failure",
                LastErrorAt = now,
                BackoffLevel = 2,
                DiscoveredClientId = "discovered-client",
                TokenUrl = OldOrigin + "/oauth/token",
                Capabilities = "[\"safe-full-sync\"]",
                ProtocolVersion = "1",
                LastCapabilityCheckAt = now,
                CapabilityWarning = "client id changed",
                ClockOffsetMilliseconds = 1500,
                Cursors = "{\"Projects\":7}",
                PendingDirectiveCount = 3,
                ServerDirectivesEnabled = true,
            });
            db.ManagerSyncRecords.Add(new ManagerSyncRecord { EntityType = ManagerSyncEntityType.Projects, SourceId = Guid.NewGuid(), DtoHash = "a", Revision = 7, AcknowledgedRevision = 7 });
            db.ManagerSyncRecords.Add(new ManagerSyncRecord { EntityType = ManagerSyncEntityType.Features, SourceId = Guid.NewGuid(), DtoHash = "b", Revision = 9, AcknowledgedRevision = 8 });
            db.ManagerDirectiveJournal.Add(new ManagerDirectiveJournalEntry { DirectiveId = "applied-unreported", Origin = OldOrigin, Type = "RunFeature", State = ManagerDirectiveState.Applied, Outcome = ManagerDirectiveOutcome.Completed, AppliedAt = now });
            db.ManagerDirectiveJournal.Add(new ManagerDirectiveJournalEntry { DirectiveId = "acknowledged", Origin = OldOrigin, Type = "AddFeatureComment", State = ManagerDirectiveState.Acknowledged });
            db.ManagerDirectiveJournal.Add(new ManagerDirectiveJournalEntry { DirectiveId = "reported", Origin = OldOrigin, Type = "MarkFeatureReady", State = ManagerDirectiveState.Reported, ReportedAt = now });
            db.ManagerDirectiveJournal.Add(new ManagerDirectiveJournalEntry { DirectiveId = "already-abandoned", Origin = "https://older.example.com", Type = "RunFeature", State = ManagerDirectiveState.Abandoned });
            db.SaveChanges();
            return 0;
        });
        return key;
    }

    private static string Snapshot(ServiceFactory factory) => factory.WithDb(db => System.Text.Json.JsonSerializer.Serialize(new
    {
        state = db.ManagerSyncStates.ToList(),
        records = db.ManagerSyncRecords.OrderBy(r => r.Revision).ToList(),
        journal = db.ManagerDirectiveJournal.OrderBy(j => j.DirectiveId).ToList(),
    }));
}
