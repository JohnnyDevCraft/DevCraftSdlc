using System.Globalization;
using DevCraft.Core.ServiceControl;

namespace DevCraft.Cli;

/// <summary>
/// The two verbs an installer calls from the unpacked package, so an upgrade depends on the new code and not on what is
/// installed (WI-160 R8, R10). The exit code is 0 or 1 whatever happens: installers read 2 as "this package does not know
/// the verb".
/// </summary>
public sealed class InstallerVerbs(Func<ServicePaths, IServiceManager> createManager, IServiceHealth health, WaitClock clock)
{
    public const string Usage =
        "For installers: devcraft service prepare-upgrade --install-dir <folder> [--json] | verify --install-dir <folder> [--timeout <seconds>]";

    private const string Prepare = "prepare-upgrade";
    private const string Verify = "verify";

    public static InstallerVerbs Create() => new(paths => ServiceManagerFactory.Create(paths), new HttpServiceHealth(), new WaitClock());

    public static bool Knows(string verb) =>
        verb.Equals(Prepare, StringComparison.OrdinalIgnoreCase) || verb.Equals(Verify, StringComparison.OrdinalIgnoreCase);

    public int Run(IReadOnlyList<string> args, TextWriter output)
    {
        var folder = Option(args, "--install-dir");
        var limit = Limit(args);
        if (folder is null || limit is null)
        {
            output.WriteLine(Usage);
            return 1;
        }

        try
        {
            return args[0].Equals(Verify, StringComparison.OrdinalIgnoreCase)
                ? VerifyService(folder, limit.Value, output)
                : PrepareUpgrade(folder, args.Contains("--json", StringComparer.OrdinalIgnoreCase), output);
        }
        catch (Exception exception)
        {
            // Any failure must stop the installer before it changes a file, so none may leave here as another exit code.
            output.WriteLine($"The DevCraft service of {folder} could not be checked (settings: {Path.Combine(folder, "AppConfig.json")}): {exception.Message}");
            return 1;
        }
    }

    private static string? Option(IReadOnlyList<string> args, string name)
    {
        var index = args.ToList().FindIndex(a => a.Equals(name, StringComparison.OrdinalIgnoreCase));
        return index >= 0 && index + 1 < args.Count && args[index + 1] is { Length: > 0 } value && !value.StartsWith("--", StringComparison.Ordinal) ? value : null;
    }

    /// <summary>Null when <c>--timeout</c> is there without a number of seconds.</summary>
    private static TimeSpan? Limit(IReadOnlyList<string> args)
    {
        if (!args.Contains("--timeout", StringComparer.OrdinalIgnoreCase))
        {
            return ServiceVerifier.DefaultLimit;
        }

        return int.TryParse(Option(args, "--timeout"), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) && seconds > 0
            ? TimeSpan.FromSeconds(seconds)
            : null;
    }

    private int PrepareUpgrade(string folder, bool json, TextWriter output)
    {
        var manager = createManager(ServiceInstallation.Paths(folder));
        var result = manager.Stop();
        ServiceOutput.Write(output, json, result, manager, result.Ok ? "No DevCraft service of this install folder is running." : $"Failed to stop the service: {result.Error}");
        return result.Ok ? 0 : 1;
    }

    private int VerifyService(string folder, TimeSpan limit, TextWriter output)
    {
        var result = new ServiceVerifier(health, clock).Verify(ServiceInstallation.Paths(folder), DevCraftCurrentVersionProvider.Get(), limit);
        output.WriteLine(result.Ok ? "The DevCraft service is running." : result.Error);
        return result.Ok ? 0 : 1;
    }
}
