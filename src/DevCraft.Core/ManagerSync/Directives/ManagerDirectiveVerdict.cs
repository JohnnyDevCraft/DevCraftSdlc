using DevCraft.Core.Domain.ManagerSync;

namespace DevCraft.Core.ManagerSync.Directives;

/// <summary>The final result of running one directive: what is reported to Manager and why.</summary>
public sealed record ManagerDirectiveVerdict(ManagerDirectiveOutcome Outcome, string Message)
{
    public static ManagerDirectiveVerdict Completed(string message) => new(ManagerDirectiveOutcome.Completed, message);

    public static ManagerDirectiveVerdict Rejected(string message) => new(ManagerDirectiveOutcome.Rejected, message);

    public static ManagerDirectiveVerdict Failed(string message) => new(ManagerDirectiveOutcome.Failed, message);
}
