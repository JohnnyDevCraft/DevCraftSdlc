using DevCraft.Cli.Scope;
using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Scope;

namespace DevCraft.Cli.Menus;

/// <summary>
/// The no-argument path: probe the service, check it is the instance whose token the CLI read, resolve the launch
/// scope, then open the main menu (Beta 12 TASK-013). Creates no <c>.devcraft</c> folder and no legacy store.
/// </summary>
public sealed class CliStartup(IDevCraftApiClient client, IConsoleInteraction console, ServiceUnavailableMenu recovery)
{
    public void Run(Action<CliSession> openMenu, Func<ApiResult<LaunchScope>> resolveScope, string? launchDirectory = null, bool checkDataFolder = true)
    {
        CliSession probe = new(client, console, LaunchScope.Global, launchDirectory ?? Environment.CurrentDirectory, recovery);
        try
        {
            while (true)
            {
                ApiResult<HealthResponse> health = probe.Call(ct => client.GetHealthAsync(ct));
                if (health.IsSuccess && (!checkDataFolder || SameDataFolder(health.Value)))
                {
                    break;
                }

                string reason = health.IsSuccess
                    ? $"The service at {client.Connection.BaseUrl} uses the data folder {health.Value?.DataFolder}, but this CLI read its token from {client.Connection.DataFolder}. Point both at the same AppConfig.json."
                    : health.Message ?? "The DevCraft service did not answer.";
                if (!recovery.Recover(reason))
                {
                    return;
                }
            }

            ApiResult<LaunchScope> scope = probe.Call(_ => Task.FromResult(resolveScope()));
            if (!scope.IsSuccess || scope.Value is null)
            {
                console.WriteStatus(scope.Message ?? "Could not work out the launch scope; using global scope.");
            }

            LaunchScope resolved = scope.Value ?? LaunchScope.Global;
            CliScopeHeader.Label = resolved.Label;
            openMenu(new CliSession(client, console, resolved, probe.LaunchDirectory, recovery));
        }
        catch (CliExitException)
        {
        }
    }

    private bool SameDataFolder(HealthResponse? health) =>
        health?.DataFolder is { Length: > 0 } folder && PathCanonicalizer.Same(folder, client.Connection.DataFolder);
}
