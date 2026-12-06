using System.Net;
using System.Text;
using DevCraft.Core.ManagerSync.Api;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>The named "manager" client (TASK-062): fixed timeout, and no request logging even at Trace (R15, TEST-063).</summary>
public sealed class ManagerSyncHttpClientRegistrationTests
{
    private const string AccessToken = "fake-access-token-Zq9wX3";
    private const string RefreshToken = "fake-refresh-token-Lm4pK7";

    [Fact]
    public void ManagerClientHasTheFixedTimeout()
    {
        using var provider = Build(new ManagerSyncCapturingLoggerProvider(), out _);

        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(ManagerSyncHttpClient.Name);

        Assert.Equal(ManagerSyncTimeouts.Default.Token, client.Timeout);
        Assert.IsType<ManagerSyncApi>(provider.GetRequiredService<IManagerSyncApi>());
    }

    [Fact]
    public void ManagerClientNeverFollowsRedirects()
    {
        // N6: a 307/308 on the token endpoint would re-POST the refresh token or verifier to the redirect target,
        // sidestepping the same-origin check on the discovered token URL.
        var services = new ServiceCollection();
        services.AddManagerSyncApi();
        using var provider = services.BuildServiceProvider();

        HttpMessageHandler? handler = provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(ManagerSyncHttpClient.Name);
        while (handler is DelegatingHandler delegating)
        {
            handler = delegating.InnerHandler;
        }

        var followsRedirects = handler switch
        {
            SocketsHttpHandler sockets => sockets.AllowAutoRedirect,
            HttpClientHandler client => client.AllowAutoRedirect,
            _ => throw new Xunit.Sdk.XunitException($"Unexpected primary handler {handler?.GetType().Name}."),
        };
        Assert.False(followsRedirects);
    }

    [Fact]
    public async Task HttpClientLoggingNeverSeesTokens()
    {
        var logs = new ManagerSyncCapturingLoggerProvider();
        using var provider = Build(logs, out var requests);
        var api = provider.GetRequiredService<IManagerSyncApi>();
        var context = new ManagerSyncCallContext(new Uri("https://manager.example.test"), AccessToken, Guid.NewGuid());

        await api.GetCurrentInstallationAsync(context);
        await api.RefreshTokenAsync(new ManagerSyncTokenRefresh(new Uri("https://manager.example.test/oauth/token"), "client", RefreshToken));

        Assert.Equal(2, requests.Count);
        Assert.Equal($"Bearer {AccessToken}", requests[0].Headers.Authorization?.ToString());
        Assert.DoesNotContain(logs.Lines, line => line.Contains("System.Net.Http", StringComparison.Ordinal));
        Assert.DoesNotContain(logs.Lines, line => line.Contains(AccessToken, StringComparison.Ordinal) || line.Contains(RefreshToken, StringComparison.Ordinal));
    }

    private static ServiceProvider Build(ManagerSyncCapturingLoggerProvider logs, out List<HttpRequestMessage> requests)
    {
        var sent = new List<HttpRequestMessage>();
        requests = sent;
        var services = new ServiceCollection();
        services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Trace).AddProvider(logs));
        services.AddManagerSyncApi();
        services.AddHttpClient(ManagerSyncHttpClient.Name).ConfigurePrimaryHttpMessageHandler(() => new ManagerSyncStubHandler(request =>
        {
            sent.Add(request);
            return new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
        }));
        return services.BuildServiceProvider();
    }
}
