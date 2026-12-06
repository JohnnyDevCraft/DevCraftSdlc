using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Api;
using DevCraft.Core.ManagerSync.Connection;

namespace DevCraft.Core.Tests.ManagerSync.Connection;

/// <summary>TEST-070 (TASK-070, R4, A13): only a discovery document that points at the configured origin is trusted.</summary>
public class ManagerDiscoveryValidatorTests
{
    private const string Origin = "https://manager.example.com";

    private static ManagerSyncDiscovery Good(
        string authorize = Origin + "/oauth/authorize",
        string token = Origin + "/oauth/token",
        string redirect = "http://127.0.0.1:53682/callback",
        string[]? scopes = null,
        string clientId = "019b-desktop-client") =>
        new(clientId, authorize, token, redirect, scopes ?? ["sync"], "S256", "1", ["safe-full-sync"]);

    [Fact]
    public void AcceptsTheGoodDocument()
    {
        var check = ManagerDiscoveryValidator.Validate(Good(), Origin, ManagerLoopbackHttp.Refused);

        Assert.Null(check.Error);
        var endpoints = check.Endpoints!;
        Assert.Equal("019b-desktop-client", endpoints.ClientId);
        Assert.Equal(new Uri(Origin + "/oauth/authorize"), endpoints.AuthorizeUrl);
        Assert.Equal(new Uri(Origin + "/oauth/token"), endpoints.TokenUrl);
        Assert.Equal(["safe-full-sync"], endpoints.Capabilities);
        Assert.Equal("1", endpoints.ProtocolVersion);
        Assert.True(endpoints.Discovered);
    }

    public static TheoryData<string, ManagerSyncDiscovery> Refused => new()
    {
        { "foreign authorize origin", Good(authorize: "https://evil.example.com/oauth/authorize") },
        { "foreign token origin", Good(token: "https://evil.example.com/oauth/token") },
        { "token on another port", Good(token: "https://manager.example.com:8443/oauth/token") },
        { "http authorize", Good(authorize: "http://manager.example.com/oauth/authorize") },
        { "http token", Good(token: "http://manager.example.com/oauth/token") },
        { "different redirect", Good(redirect: "http://127.0.0.1:53683/callback") },
        { "localhost redirect", Good(redirect: "http://localhost:53682/callback") },
        { "missing sync scope", Good(scopes: ["read"]) },
        { "empty client id", Good(clientId: " ") },
        { "relative token url", Good(token: "/oauth/token") },
    };

    [Theory]
    [MemberData(nameof(Refused))]
    public void RefusesAnythingElse(string reason, ManagerSyncDiscovery document)
    {
        var check = ManagerDiscoveryValidator.Validate(document, Origin, ManagerLoopbackHttp.Refused);

        Assert.True(check.Endpoints is null, reason);
        Assert.False(string.IsNullOrWhiteSpace(check.Error), reason);
    }

    [Fact]
    public void LoopbackHttpDiscoveryPassesOnlyWithTheSwitchOn()
    {
        const string local = "http://127.0.0.1:8123";
        var document = Good(authorize: local + "/oauth/authorize", token: local + "/oauth/token");

        Assert.NotNull(ManagerDiscoveryValidator.Validate(document, local, ManagerLoopbackHttp.Allowed).Endpoints);
        Assert.Null(ManagerDiscoveryValidator.Validate(document, local, ManagerLoopbackHttp.Refused).Endpoints);
    }

    [Fact]
    public async Task NotFoundWithoutOverrideSaysTheManagerDoesNotPublishItsClient()
    {
        var api = new FakeManagerSyncApi
        {
            Discovery = _ => ManagerSyncResult<ManagerSyncDiscovery>.Failure(
                new ManagerSyncError(ManagerSyncErrorKind.DesktopClientNotConfigured, 404, "Desktop client is not configured.")),
        };

        var check = await ManagerDiscoveryValidator.ResolveAsync(api, Origin, clientIdOverride: null, ManagerLoopbackHttp.Refused);

        Assert.Null(check.Endpoints);
        Assert.Equal("This Manager does not publish its desktop client (WI-129).", check.Error);
    }

    [Fact]
    public async Task OverrideSkipsDiscoveryAndUsesPassportDefaultsWithNoCapabilities()
    {
        var api = new FakeManagerSyncApi();

        var check = await ManagerDiscoveryValidator.ResolveAsync(api, Origin, "operator-client", ManagerLoopbackHttp.Refused);

        Assert.Equal(0, api.DiscoveryCalls);
        var endpoints = check.Endpoints!;
        Assert.Equal("operator-client", endpoints.ClientId);
        Assert.Equal(new Uri(Origin + "/oauth/authorize"), endpoints.AuthorizeUrl);
        Assert.Equal(new Uri(Origin + "/oauth/token"), endpoints.TokenUrl);
        Assert.Empty(endpoints.Capabilities);
        Assert.False(endpoints.Discovered);
    }

    [Fact]
    public async Task ResolveValidatesTheDiscoveredDocument()
    {
        var api = new FakeManagerSyncApi { Discovery = _ => ManagerSyncResult<ManagerSyncDiscovery>.Success(Good(token: "https://evil.example.com/t"), 200) };

        var check = await ManagerDiscoveryValidator.ResolveAsync(api, Origin, null, ManagerLoopbackHttp.Refused);

        Assert.Null(check.Endpoints);
        Assert.Contains("token", check.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ServerFailureDuringDiscoveryIsAPlainReason()
    {
        var api = new FakeManagerSyncApi
        {
            Discovery = _ => ManagerSyncResult<ManagerSyncDiscovery>.Failure(new ManagerSyncError(ManagerSyncErrorKind.ServerFailure, 500, "Manager failed.")),
        };

        var check = await ManagerDiscoveryValidator.ResolveAsync(api, Origin, null, ManagerLoopbackHttp.Refused);

        Assert.Null(check.Endpoints);
        Assert.Contains("Manager failed.", check.Error);
    }
}
