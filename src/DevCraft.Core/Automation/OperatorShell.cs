using System.Diagnostics;
using System.Text;

namespace DevCraft.Core.Automation;

/// <summary>
/// The operator's own shell with the profile loaded (RT-7, research R-6): <c>$SHELL -l -i -c</c> on macOS and Linux,
/// PowerShell with the user profile on Windows. The configured executable overrides the default.
/// </summary>
public sealed class OperatorShell(string? configuredExecutable = null, bool? windows = null) : IShellRunner
{
    private readonly bool _windows = windows ?? OperatingSystem.IsWindows();

    public string Executable => !string.IsNullOrWhiteSpace(configuredExecutable)
        ? configuredExecutable!
        : _windows
            ? (CommandExists("pwsh") ? "pwsh" : "powershell")
            : Environment.GetEnvironmentVariable("SHELL") is { Length: > 0 } shell ? shell : "/bin/zsh";

    public IReadOnlyList<string> Arguments(string commandLine) => _windows
        ? ["-NoLogo", "-NonInteractive", "-Command", commandLine]
        : ["-l", "-i", "-c", commandLine];

    public string Quote(string value) => _windows
        ? "'" + QuotePowerShellContent(value) + "'"
        : "'" + value.Replace("'", "'\\''") + "'";

    /// <summary>
    /// PowerShell treats the typographic single quotes (U+2018, U+2019, U+201A, U+201B) as delimiters too, so each
    /// one is doubled like the ASCII apostrophe, as <c>CodeGeneration.EscapeSingleQuotedStringContent</c> does.
    /// </summary>
    private static string QuotePowerShellContent(string value)
    {
        var builder = new StringBuilder(value.Length + 2);
        foreach (var c in value)
        {
            if (c is '\'' or '\u2018' or '\u2019' or '\u201A' or '\u201B')
            {
                builder.Append(c);
            }

            builder.Append(c);
        }

        return builder.ToString();
    }

    public ProcessStartInfo CreateStartInfo(string commandLine, string workingDirectory)
    {
        var info = new ProcessStartInfo
        {
            FileName = Executable,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in Arguments(commandLine))
        {
            info.ArgumentList.Add(argument);
        }

        return info;
    }

    public async Task<ShellResult> RunAsync(string commandLine, string workingDirectory, CancellationToken cancellationToken = default)
    {
        using var process = Process.Start(CreateStartInfo(commandLine, workingDirectory))
                            ?? throw new InvalidOperationException($"Could not start {Executable}.");
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = process.StandardError.ReadToEndAsync(cancellationToken);
        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Cancelled or timed out: stop the shell and everything it started, so no agent keeps running unseen.
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // It exited on its own in the meantime.
            }

            throw;
        }

        return new ShellResult(process.ExitCode, await output, await error);
    }

    /// <summary>How long the last output may take to arrive after the command ended.</summary>
    private static readonly TimeSpan OutputDrain = TimeSpan.FromSeconds(2);

    public async Task<int> RunLoggedAsync(string commandLine, string workingDirectory, string logFile, CancellationToken cancellationToken = default)
    {
        // What a failing test prints may hold a secret: the log is the operator's only (Security Review finding 3).
        await using var log = PrivateFolder.CreateFile(logFile);
        using var writing = new SemaphoreSlim(1, 1);
        using var process = Process.Start(CreateStartInfo(commandLine, workingDirectory))
                            ?? throw new InvalidOperationException($"Could not start {Executable}.");
        process.StandardInput.Close();
        using var stopReading = new CancellationTokenSource();
        var reading = Task.WhenAll(Copy(process.StandardOutput.BaseStream), Copy(process.StandardError.BaseStream));
        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // It exited on its own in the meantime.
            }

            throw;
        }
        finally
        {
            // A build server left running keeps the pipes open for ever; the command's own output is already here.
            await Task.WhenAny(reading, Task.Delay(OutputDrain, CancellationToken.None));
            await stopReading.CancelAsync();
            await reading;
        }

        return process.ExitCode;

        async Task Copy(Stream source)
        {
            var buffer = new byte[8192];
            try
            {
                while (await source.ReadAsync(buffer, stopReading.Token) is > 0 and var count)
                {
                    await writing.WaitAsync(CancellationToken.None);
                    try
                    {
                        await log.WriteAsync(buffer.AsMemory(0, count), CancellationToken.None);
                        await log.FlushAsync(CancellationToken.None);
                    }
                    finally
                    {
                        writing.Release();
                    }
                }
            }
            catch (Exception exception) when (exception is OperationCanceledException or IOException or ObjectDisposedException)
            {
                // Nothing more to read.
            }
        }
    }

    private static bool CommandExists(string name)
    {
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        return path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Any(dir => File.Exists(Path.Combine(dir, name + ".exe")) || File.Exists(Path.Combine(dir, name)));
    }
}
