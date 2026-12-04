using DevCraft.Core.Api;

namespace DevCraft.Service.Tests;

/// <summary>The real typed client over the in-memory service, as the CLI uses it.</summary>
public static class ServiceApiClients
{
    public static DevCraftApiClient Create(ServiceFactory factory, out RecordingDelegatingHandler recorder)
    {
        factory.CreateClient().Dispose();
        recorder = new RecordingDelegatingHandler(factory.Server.CreateHandler());
        var connection = new DevCraftApiConnection("http://localhost", Path.Combine(factory.DataFolder, "api-token"), recorder);
        return new DevCraftApiClient(connection);
    }
}
