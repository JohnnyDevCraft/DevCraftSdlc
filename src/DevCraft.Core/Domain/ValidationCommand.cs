namespace DevCraft.Core.Domain;

/// <summary>
/// One build or test command a Build &amp; Test run asked DevCraft to run (WI-145 R33). DevCraft runs it and records the
/// exit code itself, so an agent cannot report a result that did not happen.
/// </summary>
public class ValidationCommand
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RunId { get; set; }
    public AgentRun Run { get; set; } = null!;
    public ValidationCommandKind Kind { get; set; }
    public string Command { get; set; } = "";
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? EndedAt { get; set; }
    public int? ExitCode { get; set; }

    /// <summary>How the command ended; null while it runs.</summary>
    public ValidationCommandResult? Result { get; set; }

    /// <summary>The output file under the data folder.</summary>
    public string? LogPath { get; set; }
}
