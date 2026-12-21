using System.Globalization;

namespace DevCraft.Core.ServiceControl;

/// <summary>
/// The lines that tell the operator what a service command did besides its result (WI-160 R4). A process that is still there
/// is named by <see cref="ServiceResult.Error"/>.
/// </summary>
public static class ServiceReport
{
    public static IEnumerable<string> Lines(ServiceResult result)
    {
        foreach (var process in result.Swept)
        {
            var pid = process.Pid.ToString(CultureInfo.InvariantCulture);
            if (process.Outcome == SweepOutcome.Graceful)
            {
                yield return $"Stopped leftover devcraft-service process {pid}.";
            }
            else if (process.Outcome == SweepOutcome.Forced)
            {
                yield return $"Stopped leftover devcraft-service process {pid} (forced).";
            }
        }

        if (result.Note is { } note)
        {
            yield return note;
        }
    }
}
