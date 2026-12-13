using DevCraft.Core.Domain;
using DevCraft.Core.Workflow.AutoMerge;

namespace DevCraft.Core.Tests.AutoMerge;

/// <summary>TEST-508 (WI-145 R34, R35): only a finished run whose build and tests all exited 0 on unchanged files passes.</summary>
public sealed class ValidationDecisionTests
{
    private static ValidationCommand Command(ValidationCommandKind kind, int? exit = 0, ValidationCommandResult? result = ValidationCommandResult.Exited) =>
        new() { Kind = kind, Command = "run " + kind, ExitCode = exit, Result = result };

    private static readonly ValidationCommand Build = Command(ValidationCommandKind.Build);
    private static readonly ValidationCommand Test = Command(ValidationCommandKind.Test);

    private static readonly ValidationFacts Good = new(AgentRunOutcome.Completed, AgentRunEndReason.Report, "finished", [Build, Test], false, false, false, false);

    [Fact]
    public void OneBuildAndOneTestAtExitCodeZeroPass() => Assert.Null(ValidationDecision.Failure(Good));

    /// <summary>Code Review finding 1: the agent's counts never help, but a failure it reports always counts.</summary>
    [Fact]
    public void ReportedPassesNeverHelp() =>
        Assert.Contains("ran no test", ValidationDecision.Failure(Good with { Commands = [Build], ReportedTestsFailed = 0 }));

    public static TheoryData<string, ValidationFacts> Failures => new()
    {
        { "ran no test", Good with { Commands = [Build] } },
        { "ran no build", Good with { Commands = [Test] } },
        { "Nothing was built", Good with { Commands = [] } },
        { "exit code 1", Good with { Commands = [Build, Test, Command(ValidationCommandKind.Test, 1)] } },
        { "result is unknown", Good with { Commands = [Build, Test, Command(ValidationCommandKind.Test, null, ValidationCommandResult.TimedOut)] } },
        { "result is unknown", Good with { Commands = [Build, Test, Command(ValidationCommandKind.Test, null, null)] } },
        { "tracked files", Good with { TrackedChanges = true } },
        { "no longer stands", Good with { FolderMoved = true } },
        { "The branch changed", Good with { HeadChanged = true } },
        { "base branch changed", Good with { BaseChanged = true } },
        { "time limit", Good with { RunOutcome = AgentRunOutcome.TimedOut, EndReason = AgentRunEndReason.Timeout } },
        { "time limit", Good with { EndReason = AgentRunEndReason.Timeout } },
        { "canceled", Good with { RunOutcome = AgentRunOutcome.Canceled, EndReason = AgentRunEndReason.Cancel } },
        { "service stopped", Good with { RunOutcome = AgentRunOutcome.Released, EndReason = AgentRunEndReason.ServiceStop } },
        { "service stopped", Good with { RunOutcome = AgentRunOutcome.Released, EndReason = AgentRunEndReason.Restart } },
        { "could not find or run", Good with { AgentOutcome = "blocked" } },
        { "without a report", Good with { AgentOutcome = null, RunOutcome = AgentRunOutcome.Failed, EndReason = AgentRunEndReason.Exit } },
        { "without a report", Good with { RunOutcome = null } },
        { "reported 3 failed tests", Good with { ReportedTestsFailed = 3 } },
    };

    [Theory]
    [MemberData(nameof(Failures))]
    public void EverythingElseFailsWithItsReason(string reason, ValidationFacts facts) =>
        Assert.Contains(reason, ValidationDecision.Failure(facts));
}
