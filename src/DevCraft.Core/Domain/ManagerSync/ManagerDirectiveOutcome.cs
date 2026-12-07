namespace DevCraft.Core.Domain.ManagerSync;

/// <summary>The final status reported to Manager for a directive. Stored as text.</summary>
public enum ManagerDirectiveOutcome
{
    Completed,
    Rejected,
    Failed,
}
