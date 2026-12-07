using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>A service whose outbound HTTP (every named or typed <see cref="IHttpClientFactory"/> client) goes to <see cref="Outbound"/>.</summary>
public class OutboundRecordingServiceFactory : ServiceFactory
{
    public OutboundRequestRecorder Outbound { get; } = new();

    protected override void ConfigureTestServices(IServiceCollection services) =>
        services.ConfigureAll<HttpClientFactoryOptions>(options =>
            options.HttpMessageHandlerBuilderActions.Add(builder => builder.PrimaryHandler = Outbound));
}
