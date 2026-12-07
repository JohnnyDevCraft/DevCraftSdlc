using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>TEST-055: the status view is read from stored values, never calls Manager and never shows a secret (R6, R18).</summary>
[Collection("Service")]
public partial class ManagerStatusApiTests
{
    private const string RefreshToken = "rt-0123456789abcdefghijklmnopqrstuvwxyz";

    [Fact]
    public async Task NeverCallsManagerAndHidesSecrets()
    {
        using var factory = new OutboundRecordingServiceFactory();
        var client = factory.Authorized();
        var settings = await client.GetFromJsonAsync<JsonObject>("/api/manager/settings");
        var key = Guid.Parse(settings!["installationKey"]!.GetValue<string>());
        factory.Secrets.Set(ManagerSyncSecretNames.RefreshToken(key), RefreshToken);
        var at = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
        factory.WithDb(db =>
        {
            db.ManagerSyncStates.Add(new ManagerSyncState
            {
                Origin = ManagerSyncDefaults.DefaultOrigin,
                ConnectionStatus = ManagerSyncConnectionStatus.Error,
                LastPushAt = at,
                LastPullAt = at.AddSeconds(5),
                NextAttemptAt = at.AddMinutes(2),
                LastError = $"POST https://user:hunter2@manager.example.com/oauth/token?code=abc123&code_verifier=verif456 failed in {factory.DataFolder}/logs: access_token={RefreshToken}",
                LastErrorAt = at,
                DiscoveredClientId = "discovered-client",
                Capabilities = "[\"safe-full-sync\"]",
                CapabilityWarning = "The discovery document changed its client id.",
                PendingDirectiveCount = 4,
                ServerDirectivesEnabled = true,
            });
            for (var i = 0; i < ManagerSyncDefaults.HeldRecordListLimit + 10; i++)
            {
                db.ManagerSyncRecords.Add(new ManagerSyncRecord { EntityType = ManagerSyncEntityType.FeatureDocs, SourceId = Guid.NewGuid(), DtoHash = "h", Revision = i + 1, HeldReason = "Document over 1 MB." });
            }

            db.ManagerSyncRecords.Add(new ManagerSyncRecord { EntityType = ManagerSyncEntityType.Projects, SourceId = Guid.NewGuid(), DtoHash = "p", Revision = 99 });
            db.SaveChanges();
            return 0;
        });

        var text = await client.GetStringAsync("/api/manager/status");

        Assert.Empty(factory.Outbound.Requests);
        var status = JsonNode.Parse(text)!.AsObject();
        Assert.Equal("Error", status["status"]!.GetValue<string>());
        Assert.Null(status["account"]);
        Assert.Equal(key, status["installationKey"]!.GetValue<Guid>());
        Assert.Equal(Environment.MachineName, status["installationName"]!.GetValue<string>());
        Assert.Equal(ManagerSyncDefaults.DefaultOrigin, status["effectiveOrigin"]!.GetValue<string>());
        Assert.True(status["useDefaultOrigin"]!.GetValue<bool>());
        Assert.Equal(at, status["lastPushAt"]!.GetValue<DateTime>().ToUniversalTime());
        Assert.Equal(at.AddSeconds(5), status["lastPullAt"]!.GetValue<DateTime>().ToUniversalTime());
        Assert.Equal(at.AddMinutes(2), status["nextAttemptAt"]!.GetValue<DateTime>().ToUniversalTime());
        Assert.Equal(4, status["pendingDirectiveCount"]!.GetValue<int>());
        Assert.Equal(ManagerSyncDefaults.HeldRecordListLimit, status["heldRecords"]!.AsArray().Count);
        Assert.Equal(ManagerSyncDefaults.HeldRecordListLimit + 10, status["heldRecordCount"]!.GetValue<int>());
        var held = status["heldRecords"]![0]!;
        Assert.Equal("FeatureDocs", held["entityType"]!.GetValue<string>());
        Assert.Equal("Document over 1 MB.", held["reason"]!.GetValue<string>());
        Assert.NotNull(held["sourceId"]);
        Assert.Equal(["safe-full-sync"], status["capabilities"]!.AsArray().Select(c => c!.GetValue<string>()));
        Assert.Equal("The discovery document changed its client id.", status["capabilityWarning"]!.GetValue<string>());
        Assert.False(status["directivesEnabled"]!.GetValue<bool>());
        Assert.True(status["serverDirectivesEnabled"]!.GetValue<bool>());

        var error = status["lastError"]!.GetValue<string>();
        Assert.Contains("failed in", error);
        Assert.Contains(ManagerErrorRedactor.DataFolderPlaceholder, error);
        Assert.DoesNotContain("hunter2", text);
        Assert.DoesNotContain("abc123", text);
        Assert.DoesNotContain("verif456", text);
        Assert.DoesNotContain(RefreshToken, text);
        Assert.DoesNotContain(factory.DataFolder, text);
        Assert.DoesNotContain(Keys(status), name => SecretKey().IsMatch(name));
    }

    private static IEnumerable<string> Keys(JsonNode? node) => node switch
    {
        JsonObject obj => obj.SelectMany(p => Keys(p.Value).Prepend(p.Key)),
        JsonArray array => array.SelectMany(Keys),
        _ => [],
    };

    [GeneratedRegex("token|code|verifier|secret|password|clientid", RegexOptions.IgnoreCase)]
    private static partial Regex SecretKey();
}
