using System.Text.Json;
using DevCraft.Core.Api;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Connection;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>
/// TEST-079a (R15): across a full connect, refresh and disconnect run, no API response, status JSON, Core client result
/// (what the CLI prints from), callback page or log line contains a token, the code or the verifier.
/// </summary>
[Collection("Service")]
public class ManagerSecretsNeverExposedTests
{
    [Fact]
    public async Task NoTokenCodeOrVerifierAppearsAnywhere()
    {
        using var factory = new ManagerConnectServiceFactory();
        var http = factory.Authorized();
        var api = ServiceApiClients.Create(factory, out _);
        var seen = new List<string>();

        var connect = await api.ConnectManagerAsync();
        seen.Add(Text(connect));
        var query = ManagerConnectApiTests.Query(new Uri(connect.Value!.AuthorizeUrl));
        seen.Add(await http.GetStringAsync("/api/manager/status"));
        Assert.Equal(ManagerCallbackReply.Completed, await factory.Listener.DeliverAsync(query["state"], FakeManagerServer.Code));
        seen.Add(factory.Listener.LastPage!);

        var tokens = factory.Services.GetRequiredService<IManagerAccessTokenProvider>();
        await tokens.RefreshAfterUnauthorizedAsync(CancellationToken.None);
        seen.Add(Text(await api.GetManagerStatusAsync()));
        seen.Add(await http.GetStringAsync("/api/manager/status"));
        seen.Add(await http.GetStringAsync("/api/manager/settings"));

        var disconnect = await api.DisconnectManagerAsync();
        Assert.Equal(ApiResultKind.Ok, disconnect.Kind);
        seen.Add(Text(disconnect));
        seen.Add(await http.GetStringAsync("/api/manager/status"));
        seen.Add(await http.GetStringAsync("/api/service-log?pageSize=500"));
        seen.AddRange(factory.Logs.Lines);
        var logFolder = Path.Combine(factory.DataFolder, "logs");
        if (Directory.Exists(logFolder))
        {
            seen.AddRange(Directory.GetFiles(logFolder, "*", SearchOption.AllDirectories).Select(File.ReadAllText));
        }

        var verifier = factory.Manager.Requests.First(r => r.Path == "/oauth/token").Body!
            .Split('&').Select(p => p.Split('=', 2)).Single(p => p[0] == "code_verifier")[1];
        var secrets = factory.Manager.IssuedTokens.Concat([FakeManagerServer.Code, Uri.UnescapeDataString(verifier)]).ToList();
        Assert.Equal(4, factory.Manager.IssuedTokens.Count);
        Assert.Contains(seen, text => text.Contains("connected to DevCraft Manager", StringComparison.Ordinal));

        foreach (var text in seen)
        {
            foreach (var secret in secrets)
            {
                Assert.DoesNotContain(secret, text);
            }
        }
    }

    private static string Text<T>(ApiResult<T> result) => JsonSerializer.Serialize(new { result.Kind, result.Message, result.Value, result.Body });
}
