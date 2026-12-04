using System.Net;
using System.Text;
using System.Text.Json;
using DevCraft.Core.Api;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>
/// A scripted DevCraft service for fast CLI tests: answers by method and path and records every request. The real
/// <see cref="DevCraftApiClient"/> runs on top of it, so the CLI is tested against the same client it ships with.
/// </summary>
public sealed class FakeApi : HttpMessageHandler
{
    private readonly List<(string Method, string Path, Func<string?, (HttpStatusCode, string)> Respond)> _routes = [];

    public FakeApi()
    {
        TokenFile = Path.Combine(Path.GetTempPath(), "devcraft-fakeapi-" + Guid.NewGuid().ToString("N"), "api-token");
        Directory.CreateDirectory(Path.GetDirectoryName(TokenFile)!);
        File.WriteAllText(TokenFile, "fake-token-0123456789");
        Client = new DevCraftApiClient(new DevCraftApiConnection("http://127.0.0.1:5517", TokenFile, this));
    }

    public string TokenFile { get; }

    public DevCraftApiClient Client { get; }

    public bool Down { get; set; }

    public List<(string Method, string Path, string? Body)> Requests { get; } = [];

    /// <summary>Answers <paramref name="method"/> <paramref name="path"/> (exact, or a prefix ending in <c>*</c>).</summary>
    public FakeApi On(string method, string path, object? body, HttpStatusCode status = HttpStatusCode.OK)
    {
        var text = body as string ?? JsonSerializer.Serialize(body, DevCraftApiClient.Json);
        _routes.Insert(0, (method, path, _ => (status, text)));
        return this;
    }

    public FakeApi On(string method, string path, Func<string?, (HttpStatusCode, string)> respond)
    {
        _routes.Insert(0, (method, path, respond));
        return this;
    }

    public IEnumerable<(string Method, string Path, string? Body)> Sent(string method, string pathStart) =>
        Requests.Where(r => r.Method == method && r.Path.StartsWith(pathStart, StringComparison.Ordinal));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        var path = request.RequestUri!.PathAndQuery;
        Requests.Add((request.Method.Method, path, body));
        if (Down)
        {
            throw new HttpRequestException("Connection refused");
        }

        foreach (var (method, route, respond) in _routes)
        {
            var matches = route.EndsWith('*') ? path.StartsWith(route[..^1], StringComparison.Ordinal) : path == route;
            if (method == request.Method.Method && matches)
            {
                var (status, text) = respond(body);
                return new HttpResponseMessage(status) { Content = new StringContent(text, Encoding.UTF8, "application/json") };
            }
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent($"{{\"error\":\"No fake route for {request.Method} {path}.\"}}") };
    }
}
