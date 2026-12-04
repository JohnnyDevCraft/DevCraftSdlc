using DevCraft.Cli.Menus;

namespace DevCraft.Cli.Situation;

/// <summary>
/// Settings > Import Situational Awareness Logs (TASK-085, R7.9): runs the Version 1 import in the service and shows
/// the full report.
/// </summary>
public sealed class SituationImportScreen(CliSession session)
{
    public void Run()
    {
        session.Console.WriteStatus("Importing Version 1 situational awareness logs from the profile's situation folder...");
        var result = session.Call(ct => session.Client.ImportSituationV1Async(ct));
        if (!result.IsSuccess || result.Value is null)
        {
            session.Report(result);
            session.Console.WaitForEnter("Press Enter to return");
            return;
        }

        foreach (string line in SituationImportReportFormatter.Lines(result.Value))
        {
            session.Console.WriteStatus(line);
        }

        session.Console.WaitForEnter("Press Enter to return");
    }
}
