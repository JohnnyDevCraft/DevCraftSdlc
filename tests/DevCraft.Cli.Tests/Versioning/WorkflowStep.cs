namespace DevCraft.Cli.Tests.Versioning;

/// <summary>One step of a GitHub Actions job: its name and its <c>run:</c> text (empty for <c>uses:</c> steps).</summary>
internal sealed record WorkflowStep(string Name, string Run);
