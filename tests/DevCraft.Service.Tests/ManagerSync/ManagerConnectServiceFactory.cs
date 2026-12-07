using DevCraft.Core.ManagerSync.Api;
using DevCraft.Core.ManagerSync.Connection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>A service that signs in to <see cref="FakeManagerServer"/> through <see cref="FakeManagerCallbackListener"/>; no port, no network.</summary>
public sealed class ManagerConnectServiceFactory(DevCraft.Core.Secrets.ISecretStore? secrets = null) : ServiceFactory
{
    public FakeManagerServer Manager { get; } = new();

    public FakeManagerCallbackListener Listener { get; } = new();

    public ManagerSyncCapturingLoggerProvider Logs { get; } = new();

    protected override void ConfigureTestServices(IServiceCollection services)
    {
        if (secrets is not null)
        {
            services.AddSingleton(secrets);
        }

        services.AddSingleton<IManagerCallbackListener>(Listener);
        services.AddSingleton<ILoggerProvider>(Logs);
        services.Configure<HttpClientFactoryOptions>(ManagerSyncHttpClient.Name, options =>
            options.HttpMessageHandlerBuilderActions.Add(builder => builder.PrimaryHandler = Manager));
    }
}
