using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using DevCraft.Core.Data;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Connection;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>TEST-077 and TEST-078 (TASK-074, TASK-076, R4, R10, R11): Connect returns the authorize URL and the callback completes the sign-in.</summary>
[Collection("Service")]
public class ManagerConnectApiTests
{
    [Fact]
    public async Task ConnectReturnsUrlAndCompletes()
    {
        using var factory = new ManagerConnectServiceFactory();
        var client = factory.Authorized();

        var connect = await client.PostAsync("/api/manager/connect", null);
        Assert.Equal(HttpStatusCode.OK, connect.StatusCode);
        var authorizeUrl = new Uri((await connect.Content.ReadFromJsonAsync<JsonObject>())!["authorizeUrl"]!.GetValue<string>());
        var query = Query(authorizeUrl);

        Assert.Equal(ManagerSyncDefaults.DefaultOrigin + "/oauth/authorize", authorizeUrl.GetLeftPart(UriPartial.Path));
        Assert.Equal(FakeManagerServer.ClientId, query["client_id"]);
        Assert.Equal("http://127.0.0.1:53682/callback", query["redirect_uri"]);
        Assert.Equal("code", query["response_type"]);
        Assert.Equal("sync", query["scope"]);
        Assert.Equal("S256", query["code_challenge_method"]);
        Assert.Equal(43, query["code_challenge"].Length);
        Assert.True(query["state"].Length >= 43);
        Assert.True(factory.Listener.IsListening);
        Assert.Equal("Connecting", await Status(client));

        // A wrong state is refused and exchanges nothing.
        Assert.Equal(ManagerCallbackReply.WrongState, await factory.Listener.DeliverAsync("forged-state", "forged-code"));
        Assert.DoesNotContain(factory.Manager.Requests, r => r.Path == "/oauth/token");

        Assert.Equal(ManagerCallbackReply.Completed, await factory.Listener.DeliverAsync(query["state"], FakeManagerServer.Code));

        Assert.False(factory.Listener.IsListening);
        Assert.Contains("You can close this window", factory.Listener.LastPage);
        var status = await client.GetFromJsonAsync<JsonObject>("/api/manager/status");
        Assert.Equal("Connected", status!["status"]!.GetValue<string>());
        Assert.True(status["serverDirectivesEnabled"]!.GetValue<bool>());
        Assert.Equal(["safe-full-sync"], status["capabilities"]!.AsArray().Select(c => c!.GetValue<string>()));
        Assert.Null(status["account"]);

        var requests = factory.Manager.Requests;
        Assert.Equal(
            ["GET /api/v1/oauth/desktop-client", "POST /oauth/token", "POST /api/v1/installations/register", "GET /api/v1/installations/current"],
            requests.Select(r => $"{r.Method} {r.Path}"));

        var token = Form(requests[1].Body!);
        Assert.Equal("authorization_code", token["grant_type"]);
        Assert.Equal(FakeManagerServer.Code, token["code"]);
        Assert.Equal("http://127.0.0.1:53682/callback", token["redirect_uri"]);
        Assert.Equal(FakeManagerServer.ClientId, token["client_id"]);
        Assert.Equal(query["code_challenge"], S256(token["code_verifier"]));

        var key = status["installationKey"]!.GetValue<Guid>();
        var register = JsonNode.Parse(requests[2].Body!)!;
        Assert.Equal("Bearer " + FakeManagerServer.AccessToken(1), requests[2].Authorization);
        Assert.Equal(key.ToString("D"), register["installation_key"]!.GetValue<string>());
        Assert.Equal(Environment.MachineName, register["name"]!.GetValue<string>());
        Assert.Equal(Environment.MachineName, register["hostname"]!.GetValue<string>());
        Assert.False(string.IsNullOrWhiteSpace(register["operating_system"]!.GetValue<string>()));
        Assert.False(string.IsNullOrWhiteSpace(register["devcraft_version"]!.GetValue<string>()));
        Assert.False(string.IsNullOrWhiteSpace(register["service_version"]!.GetValue<string>()));
        Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, register["source_schema_version"]!.GetValue<int>());
        Assert.Equal(60, register["sync_interval_seconds"]!.GetValue<int>());
        Assert.Equal("1", register["protocol_version"]!.GetValue<string>());

        Assert.Equal(FakeManagerServer.RefreshToken(1), factory.Secrets.Get(ManagerSyncSecretNames.RefreshToken(key)));
        Assert.Single(factory.Secrets.Values);

        // The state is single use: replaying the callback is refused.
        await Assert.ThrowsAsync<InvalidOperationException>(() => factory.Listener.DeliverAsync(query["state"], FakeManagerServer.Code));
    }

    [Fact]
    public async Task RefusedSignInLeavesAPlainReason()
    {
        using var factory = new ManagerConnectServiceFactory();
        var client = factory.Authorized();
        var query = Query(await ConnectAsync(client));

        Assert.Equal(ManagerCallbackReply.Failed, await factory.Listener.DeliverAsync(query["state"], null, "access_denied"));

        var status = await client.GetFromJsonAsync<JsonObject>("/api/manager/status");
        Assert.Equal("Error", status!["status"]!.GetValue<string>());
        Assert.Contains("access_denied", status["lastError"]!.GetValue<string>());
        Assert.Empty(factory.Secrets.Values);
    }

    [Fact]
    public async Task ExpiredSignInGoesBackToNotConnected()
    {
        using var factory = new ManagerConnectServiceFactory();
        var client = factory.Authorized();
        await ConnectAsync(client);

        await factory.Listener.ExpireAsync();

        var status = await client.GetFromJsonAsync<JsonObject>("/api/manager/status");
        Assert.Equal("NotConnected", status!["status"]!.GetValue<string>());
        Assert.Contains("10 minutes", status["lastError"]!.GetValue<string>());
    }

    [Fact]
    public async Task NoProtectedStorageNoConnect()
    {
        var secrets = new UnavailableSecretStore();
        using var factory = new ManagerConnectServiceFactory(secrets);
        var client = factory.Authorized();

        var connect = await client.PostAsync("/api/manager/connect", null);

        Assert.Equal(HttpStatusCode.BadRequest, connect.StatusCode);
        var error = (await connect.Content.ReadFromJsonAsync<JsonObject>())!["error"]!.GetValue<string>();
        Assert.Contains("protected storage", error, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, secrets.WriteAttempts);
        Assert.Equal(0, factory.Listener.Starts);
        Assert.Empty(factory.Manager.Requests);
        Assert.Equal("NotConnected", await Status(client));
        Assert.Equal(0, factory.WithDb(db => db.ManagerSyncStates.Count()));
    }

    [Fact]
    public async Task UnpublishedClientGivesTheWi129Reason()
    {
        using var factory = new ManagerConnectServiceFactory();
        factory.Manager.Down = true;
        var client = factory.Authorized();

        var connect = await client.PostAsync("/api/manager/connect", null);

        Assert.Equal(HttpStatusCode.BadRequest, connect.StatusCode);
        Assert.Equal(0, factory.Listener.Starts);
        Assert.Equal("NotConnected", await Status(client));
    }

    internal static async Task<Uri> ConnectAsync(HttpClient client)
    {
        var connect = await client.PostAsync("/api/manager/connect", null);
        connect.EnsureSuccessStatusCode();
        return new Uri((await connect.Content.ReadFromJsonAsync<JsonObject>())!["authorizeUrl"]!.GetValue<string>());
    }

    internal static async Task<string> Status(HttpClient client) =>
        (await client.GetFromJsonAsync<JsonObject>("/api/manager/status"))!["status"]!.GetValue<string>();

    internal static Dictionary<string, string> Query(Uri uri) => Form(uri.Query.TrimStart('?'));

    private static Dictionary<string, string> Form(string text) =>
        text.Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(pair => pair.Split('=', 2))
            .ToDictionary(p => Uri.UnescapeDataString(p[0]), p => Uri.UnescapeDataString(p[1].Replace('+', ' ')));

    private static string S256(string verifier) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
