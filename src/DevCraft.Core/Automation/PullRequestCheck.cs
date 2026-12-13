namespace DevCraft.Core.Automation;

/// <summary>One check run or status context on the pull request's head.</summary>
public sealed record PullRequestCheck(string Name, CheckResult Result);
