using System.Globalization;

namespace DevCraft.Core.ServiceControl;

/// <summary>
/// Waits until the service on the port is the one just installed: the right version, and started from the right folder, so
/// neither an old leftover nor another install's service passes (WI-160 R10).
/// </summary>
public sealed class ServiceVerifier(IServiceHealth health, WaitClock clock)
{
    public static readonly TimeSpan DefaultLimit = TimeSpan.FromSeconds(60);

    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(500);

    public ServiceResult Verify(ServicePaths paths, string version, TimeSpan limit)
    {
        ServiceHealthAnswer? last = null;
        var found = clock.Until(
            () =>
            {
                // A service that answered and then went away says more than the silence after it.
                last = health.Read(paths.ApiPort) is { } answer ? answer : last;
                return last is not null && IsExpected(last, paths, version);
            },
            limit,
            Poll);
        if (found)
        {
            return ServiceResult.Success;
        }

        var seen = last is null
            ? "nothing answered"
            : $"the last answer came from version {last.Version ?? "unknown"} with settings {last.AppConfig ?? "unknown"}";
        var seconds = limit.TotalSeconds.ToString("0", CultureInfo.InvariantCulture);
        return ServiceResult.Fail(
            $"DevCraft {version} did not answer on port {paths.ApiPort} within {seconds} seconds: {seen}. Log: {ServiceLogLocation.Describe(paths.DataFolder)}");
    }

    private static bool IsExpected(ServiceHealthAnswer answer, ServicePaths paths, string version) =>
        answer is { Version: { } running, AppConfig: { } appConfig }
        && WithoutBuild(running) == WithoutBuild(version)
        && LinkedPath.Same(appConfig, paths.AppConfigPath);

    private static string WithoutBuild(string version) => version.Split('+')[0];
}
