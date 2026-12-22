using System.Text.Json;
using DevCraft.Core.ServiceControl;

namespace DevCraft.Cli;

/// <summary>Prints a service command's result, for a person or as the JSON the desktop app reads (WI-160 R4).</summary>
internal static class ServiceOutput
{
    public static void Write(TextWriter output, bool json, ServiceResult result, IServiceManager manager, string conclusion)
    {
        if (json)
        {
            output.WriteLine(JsonSerializer.Serialize(new
            {
                ok = result.Ok,
                error = result.Error,
                state = manager.Status().State.ToString(),
                swept = result.Swept.Select(p => new { pid = p.Pid, outcome = p.Outcome.ToString() }),
                note = result.Note,
            }));
            return;
        }

        foreach (var line in ServiceReport.Lines(result))
        {
            output.WriteLine(line);
        }

        output.WriteLine(conclusion);
    }
}
