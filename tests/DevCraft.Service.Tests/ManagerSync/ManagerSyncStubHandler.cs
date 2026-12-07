namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>A primary handler that never touches the network.</summary>
public sealed class ManagerSyncStubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(respond(request));
}
