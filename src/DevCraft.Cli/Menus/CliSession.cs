using DevCraft.Cli.Scope;
using DevCraft.Core.Api;

namespace DevCraft.Cli.Menus;

/// <summary>
/// What every screen needs: the API client, the console, the launch scope and the recovery menu. <see cref="Call{T}"/>
/// is how screens reach the service, so an unreachable service always opens recovery and Retry repeats the call.
/// </summary>
public sealed class CliSession(
    IDevCraftApiClient client,
    IConsoleInteraction console,
    LaunchScope scope,
    string launchDirectory,
    ServiceUnavailableMenu recovery)
{
    public IDevCraftApiClient Client { get; } = client;

    public IConsoleInteraction Console { get; } = console;

    public LaunchScope Scope { get; } = scope;

    public string LaunchDirectory { get; } = launchDirectory;

    public ServiceUnavailableMenu Recovery { get; } = recovery;

    /// <summary>Cross-package screen entry points (open a Feature from a Work Item, imports under Settings).</summary>
    public CliScreens Screens { get; } = new();

    /// <summary>
    /// Runs an API call; while the service is unreachable or refuses the token, shows recovery and retries. A change that was sent but got no
    /// answer is returned without a retry, because the service may have applied it. Exit throws <see cref="CliExitException"/>.
    /// </summary>
    public T Call<T>(Func<CancellationToken, Task<T>> call)
        where T : ApiResult
    {
        while (true)
        {
            T result = call(CancellationToken.None).GetAwaiter().GetResult();
            if (result.Kind == ApiResultKind.Unauthorized)
            {
                // S10: a refused token (the service moved to another data folder) is a recovery case; 401 means
                // nothing was applied, so Retry is safe.
                if (!Recovery.Recover(result.Message ?? "The DevCraft service refused the API token."))
                {
                    throw new CliExitException();
                }

                continue;
            }

            if (result.Kind != ApiResultKind.Unreachable)
            {
                return result;
            }

            if (result.MayHaveApplied)
            {
                // S1: a change that got no answer may already be applied, so it is never resent automatically.
                return (T)((ApiResult)result with { Message = $"{result.Message} The service may still be applying this; refresh before retrying." });
            }

            if (!Recovery.Recover(result.Message ?? "The DevCraft service is not reachable."))
            {
                throw new CliExitException();
            }
        }
    }

    /// <summary>Asks a yes or no question with the service's own warning text.</summary>
    public bool Confirm(string warning) =>
        Console.Select(warning, ["Yes", "No"]) == "Yes";

    /// <summary>Tells the operator how a call went: notes, refusals and errors in the service's words.</summary>
    public void Report(ApiResult result, string? done = null)
    {
        string? text = result.Kind switch
        {
            ApiResultKind.Ok => done,
            ApiResultKind.OkWithNote => result.Message,
            ApiResultKind.Declined => "Cancelled; nothing was changed.",
            _ => result.Message ?? $"The service refused the request ({result.Kind}).",
        };
        if (!string.IsNullOrWhiteSpace(text))
        {
            Console.WriteStatus(text);
        }
    }
}
