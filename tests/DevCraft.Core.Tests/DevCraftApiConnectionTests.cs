using System.Net;
using DevCraft.Core.Api;

namespace DevCraft.Core.Tests;

public sealed class DevCraftApiConnectionTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "devcraft-conn-" + Guid.NewGuid().ToString("N"));

    public DevCraftApiConnectionTests() => Directory.CreateDirectory(_folder);

    private string TokenFile => Path.Combine(_folder, "api-token");

    [Fact]
    public async Task ReadsTokenFromFileEachCall()
    {
        File.WriteAllText(TokenFile, "first-token");
        var handler = RecordingHttpHandler.Json(HttpStatusCode.OK, "{}");
        using var connection = new DevCraftApiConnection("http://127.0.0.1:5517", TokenFile, handler);

        await connection.SendAsync(HttpMethod.Get, "/api/board", null, authorize: true, CancellationToken.None);
        File.WriteAllText(TokenFile, "second-token");
        await connection.SendAsync(HttpMethod.Get, "/api/board", null, authorize: true, CancellationToken.None);

        Assert.Equal("Bearer first-token", handler.Requests[0].Authorization);
        Assert.Equal("Bearer second-token", handler.Requests[1].Authorization);
    }

    [Fact]
    public async Task UsesConfiguredPort()
    {
        File.WriteAllText(Path.Combine(_folder, "AppConfig.json"), "{ \"DataFolder\": \"" + _folder.Replace("\\", "\\\\") + "\", \"Api\": { \"Port\": 6123 } }");
        File.WriteAllText(TokenFile, "t");
        var options = Mcp.McpServerOptions.From([], () => Configuration.AppConfigStore.Load(Path.Combine(_folder, "AppConfig.json")));
        var handler = RecordingHttpHandler.Json(HttpStatusCode.OK, "{}");
        using var connection = DevCraftApiConnection.From(options, handler);

        await connection.SendAsync(HttpMethod.Get, "/api/health", null, authorize: false, CancellationToken.None);

        Assert.Equal("http://127.0.0.1:6123", connection.BaseUrl);
        Assert.Equal(Path.GetFullPath(TokenFile), Path.GetFullPath(connection.TokenFile));
        Assert.Null(handler.Requests[0].Authorization);
    }

    [Fact]
    public async Task TokenNeverAppearsInErrorsOrLogs()
    {
        const string token = "0123456789abcdef0123456789abcdef";
        File.WriteAllText(TokenFile, token);
        var echo = RecordingHttpHandler.Json(HttpStatusCode.Conflict, "{\"ok\":false,\"error\":\"bad token " + token + "\"}");
        using var connection = new DevCraftApiConnection("http://127.0.0.1:5517", TokenFile, echo);

        var response = await connection.SendAsync(HttpMethod.Get, "/api/board", null, authorize: true, CancellationToken.None);
        var result = ApiResultMapper.Map(response);

        Assert.DoesNotContain(token, response.Body);
        Assert.DoesNotContain(token, result.Message);

        var failing = new RecordingHttpHandler(_ => throw new HttpRequestException("refused " + token));
        using var down = new DevCraftApiConnection("http://127.0.0.1:5517", TokenFile, failing);
        var unreachable = await down.SendAsync(HttpMethod.Get, "/api/board", null, authorize: true, CancellationToken.None);

        Assert.Equal(ApiFailure.Unreachable, unreachable.Failure);
        Assert.DoesNotContain(token, unreachable.FailureMessage);
    }

    [Fact]
    public async Task ResponseCutOffAfterSendingIsInterrupted()
    {
        File.WriteAllText(TokenFile, "t");
        var cut = new RecordingHttpHandler(_ => throw new HttpRequestException(HttpRequestError.ResponseEnded, "The response ended prematurely."));
        using var connection = new DevCraftApiConnection("http://127.0.0.1:5517", TokenFile, cut);

        var response = await connection.SendAsync(HttpMethod.Post, "/api/things", null, authorize: true, CancellationToken.None);

        Assert.Equal(ApiFailure.Interrupted, response.Failure);
    }

    [Fact]
    public async Task RefusedConnectionIsUnreachable()
    {
        File.WriteAllText(TokenFile, "t");
        var refused = new RecordingHttpHandler(_ => throw new HttpRequestException(HttpRequestError.ConnectionError, "Connection refused"));
        using var connection = new DevCraftApiConnection("http://127.0.0.1:5517", TokenFile, refused);

        var response = await connection.SendAsync(HttpMethod.Post, "/api/things", null, authorize: true, CancellationToken.None);

        Assert.Equal(ApiFailure.Unreachable, response.Failure);
    }

    [Fact]
    public void TimeoutAtLeast150Seconds()
    {
        using var connection = new DevCraftApiConnection("http://127.0.0.1:5517", TokenFile, RecordingHttpHandler.Json(HttpStatusCode.OK, "{}"), TimeSpan.FromSeconds(5));

        Assert.True(connection.Timeout >= TimeSpan.FromSeconds(150));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
