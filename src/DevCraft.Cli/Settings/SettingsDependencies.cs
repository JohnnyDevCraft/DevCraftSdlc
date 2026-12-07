using System.Text.Json;
using DevCraft.Core.Configuration;
using DevCraft.Core.ServiceControl;

namespace DevCraft.Cli.Settings;

/// <summary>
/// What DevCraft Settings needs besides the session: the OS service manager, the browser, the sign-in clock shared by
/// Trello and DevCraft Manager, and the profile paths for Edit Soul. Every member is lazy, so building the menu touches
/// nothing.
/// </summary>
public sealed record SettingsDependencies(
    Func<IServiceManager?> ServiceManager,
    IBrowserLauncher Browser,
    SignInWait SignInWait,
    Func<StartupContext> Context)
{
    public static SettingsDependencies Production() => new(
        () =>
        {
            var config = LoadConfig();
            return ServiceManagerFactory.Create(ServicePaths.Default(DataFolders.Resolve(config), config.Api.Port));
        },
        new ProcessBrowserLauncher(),
        SignInWait.System(),
        StartupContextResolver.Resolve);

    private static AppConfig LoadConfig()
    {
        try
        {
            return AppConfigStore.Load(DataFolders.AppConfigPath());
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException($"AppConfig.json is not valid JSON: {exception.Message}", exception);
        }
    }
}
