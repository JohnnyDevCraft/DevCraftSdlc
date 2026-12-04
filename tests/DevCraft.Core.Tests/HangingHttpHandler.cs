namespace DevCraft.Core.Tests;

/// <summary>A service that accepts the request and never answers, until the caller gives up.</summary>
public sealed class HangingHttpHandler : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        throw new InvalidOperationException("unreachable");
    }
}
