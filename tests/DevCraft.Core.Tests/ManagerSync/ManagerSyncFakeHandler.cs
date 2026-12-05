using System.Net;
using System.Text;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>A scripted Manager: records every request in full (method, URI, headers, body) and answers with the scripted response.</summary>
public sealed class ManagerSyncFakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    public List<ManagerSyncRecordedRequest> Requests { get; } = [];

    public ManagerSyncRecordedRequest Last => Requests[^1];

    public static ManagerSyncFakeHandler Json(HttpStatusCode status, string body) =>
        new(_ => new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        var headers = request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase);
        Requests.Add(new ManagerSyncRecordedRequest(
            request.Method, request.RequestUri!, headers, request.Content?.Headers.ContentType?.MediaType, body));
        return respond(request);
    }
}
