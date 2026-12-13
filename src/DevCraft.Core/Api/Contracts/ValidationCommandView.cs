using DevCraft.Core.Domain;

namespace DevCraft.Core.Api.Contracts;

/// <summary>One command DevCraft ran for a Build &amp; Test run (WI-145 R34).</summary>
/// <param name="Status"><c>running</c>, <c>exited</c>, <c>timedOut</c> or <c>canceled</c>.</param>
/// <param name="LogAvailable">False once the log file was removed; the result stays.</param>
/// <param name="LogTail">The end of the output; only when one command is read.</param>
public sealed record ValidationCommandView(
    Guid Id, string Kind, string Command, string Status, int? ExitCode, double DurationSeconds, string? LogPath, bool LogAvailable, string? LogTail = null)
{
    private const int TailLength = 8000;

    public static ValidationCommandView Of(ValidationCommand command, DateTime now, bool withTail = false)
    {
        var available = File.Exists(command.LogPath);
        return new ValidationCommandView(
            command.Id,
            command.Kind == ValidationCommandKind.Build ? "build" : "test",
            command.Command,
            command.Result switch
            {
                null => "running",
                ValidationCommandResult.Exited => "exited",
                ValidationCommandResult.TimedOut => "timedOut",
                _ => "canceled",
            },
            command.ExitCode,
            Math.Round(((command.EndedAt ?? now) - command.StartedAt).TotalSeconds, 1),
            command.LogPath,
            available,
            withTail && available ? Tail(command.LogPath!) : null);
    }

    private static string Tail(string file)
    {
        // Shared: the command may still be writing.
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        stream.Seek(-Math.Min(stream.Length, TailLength), SeekOrigin.End);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
