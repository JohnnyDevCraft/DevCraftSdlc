using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;

namespace DevCraft.Cli;

/// <summary>
/// Header lines that warn about Manager settings the operator may not have made (PR #8 review 2: code review item 3,
/// security finding 1). Every agent run holds the local API token, so it can point sync at a custom origin or turn remote
/// directives on. The header shows both on every menu, not only on Settings > DevCraft Manager. The main menu refreshes
/// the lines before it draws the header; a service that is down or has no Manager API shows none.
/// </summary>
public static class CliManagerAlert
{
    /// <summary>Shown while remote directives are on; the UI banner uses the same sentence.</summary>
    public const string DirectivesOn =
        "Remote directives are on: DevCraft Manager can move, run, return and comment on Features on this machine. If you did not turn this on, turn it off in DevCraft Settings > DevCraft Manager.";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

    // Flows with the execution context like the scope line, so parallel tests do not see each other's alerts.
    private static readonly AsyncLocal<IReadOnlyList<string>?> lines = new();

    public static IReadOnlyList<string> Lines
    {
        get => lines.Value ?? [];
        set => lines.Value = value;
    }

    /// <summary>Shown while sync goes to a server other than the default DevCraft Manager; the UI banner uses the same sentence.</summary>
    public static string CustomOrigin(string origin) =>
        $"Manager sync goes to {origin}, not the default DevCraft Manager. If you did not set this, change it in DevCraft Settings > DevCraft Manager.";

    public static IReadOnlyList<string> For(ManagerStatusView status)
    {
        List<string> alerts = [];
        if (status.IsCustomOrigin)
        {
            alerts.Add(CustomOrigin(status.EffectiveOrigin));
        }

        if (status.DirectivesEnabled)
        {
            alerts.Add(DirectivesOn);
        }

        return alerts;
    }

    /// <summary>Reads the Manager status once, without the recovery menu; any failure clears the lines.</summary>
    public static void Refresh(IDevCraftApiClient client)
    {
        try
        {
            using var cancel = new CancellationTokenSource(Timeout);
            ApiResult<ManagerStatusView> status = client.GetManagerStatusAsync(cancel.Token).GetAwaiter().GetResult();
            Lines = status.IsSuccess && status.Value is not null ? For(status.Value) : [];
        }
        catch (Exception)
        {
            Lines = [];
        }
    }
}
