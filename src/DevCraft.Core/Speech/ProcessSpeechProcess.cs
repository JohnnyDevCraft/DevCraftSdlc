using System.Diagnostics;
using System.Text;

namespace DevCraft.Core.Speech;

/// <summary>
/// Starts the speech process with <see cref="ProcessStartInfo.ArgumentList"/>, no shell and no window (WI-140 R7.3,
/// Analysis A16), writes the text to stdin when asked, and kills the process when canceled.
/// </summary>
public sealed class ProcessSpeechProcess : ISpeechProcess
{
    public static ProcessStartInfo StartInfo(SpeechProcessRequest request)
    {
        var info = new ProcessStartInfo
        {
            FileName = request.FileName,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = request.StdinText is not null,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        if (request.StdinText is not null)
        {
            info.StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        }

        foreach (var argument in request.Arguments)
        {
            info.ArgumentList.Add(argument);
        }

        foreach (var (name, value) in request.Environment ?? new Dictionary<string, string>())
        {
            info.Environment[name] = value;
        }

        return info;
    }

    public async Task<SpeechProcessExit> RunAsync(SpeechProcessRequest request, CancellationToken cancellationToken)
    {
        using var process = new Process { StartInfo = StartInfo(request) };
        process.Start();
        var error = process.StandardError.ReadToEndAsync(CancellationToken.None);
        var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        try
        {
            if (request.StdinText is not null)
            {
                await process.StandardInput.WriteAsync(request.StdinText.AsMemory(), cancellationToken);
                process.StandardInput.Close();
            }

            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            Kill(process);
            throw;
        }

        await output;
        return new SpeechProcessExit(process.ExitCode, await error);
    }

    private static void Kill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill();
            }
        }
        catch (InvalidOperationException)
        {
        }
    }
}
