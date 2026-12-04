namespace DevCraft.Cli.Board;

/// <summary>What Create Branch knows about the Feature: its assigned branch, work item id and title (AN-25).</summary>
public sealed record BranchContext(string? AssignedBranch, string WorkItem, string Title);
