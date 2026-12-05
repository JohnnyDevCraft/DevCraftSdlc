using System.Net;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>
/// The primary handler of every <see cref="IHttpClientFactory"/> client in the service under test: records each outbound
/// request and answers 503, so nothing leaves the machine. Shared by TEST-055, TEST-058 and TEST-162.
/// </summary>
public sealed class OutboundRequestRecorder : HttpMessageHandler
{
    private readonly List<Uri> _requests = [];

    public IReadOnlyList<Uri> Requests
    {
        get
        {
            lock (_requests)
            {
                return [.. _requests];
            }
        }
    }

    /// <summary>Requests to <paramref name="origin"/> or below it.</summary>
    public IReadOnlyList<Uri> RequestsTo(string origin) =>
        Requests.Where(uri => uri.AbsoluteUri.StartsWith(origin.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase)
                              || uri.AbsoluteUri.TrimEnd('/').Equals(origin.TrimEnd('/'), StringComparison.OrdinalIgnoreCase)).ToList();

    /// <summary>The shared R1 check (TEST-058, TEST-162): no outbound request went to any of <paramref name="origins"/>.</summary>
    public void AssertNothingSentTo(params string[] origins)
    {
        foreach (var origin in origins)
        {
            Assert.Empty(RequestsTo(origin));
        }
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        lock (_requests)
        {
            _requests.Add(request.RequestUri!);
        }

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
    }
}
