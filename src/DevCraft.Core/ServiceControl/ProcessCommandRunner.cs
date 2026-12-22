using System.Diagnostics;

namespace DevCraft.Core.ServiceControl;

public sealed class ProcessCommandRunner : ICommandRunner
{
    /// <summary>The exit code reported when the program itself could not be started.</summary>
    public const int CouldNotStart = -1;

    public CommandResult Run(string fileName, params string[] arguments)
    {
        var info = new ProcessStartInfo(fileName)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(info)!;
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            process.WaitForExit();
            return new CommandResult(process.ExitCode, output.Result + error.Result);
        }
        catch (Exception exception)
        {
            return new CommandResult(CouldNotStart, exception.Message);
        }
    }

    public int StartDetached(string fileName, string workingDirectory)
    {
        var process = Process.Start(new ProcessStartInfo(fileName)
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = true,
            WindowStyle = ProcessWindowStyle.Hidden,
        }) ?? throw new InvalidOperationException($"Could not start {fileName}.");
        return process.Id;
    }

    public bool IsAlive(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    public void Kill(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            process.Kill(entireProcessTree: true);
        }
        catch (ArgumentException)
        {
        }
    }
}
