namespace DevCraft.Core.Automation;

/// <summary>Maps GitHub's check values to <see cref="CheckResult"/> (WI-145 R15). Values it does not list are Unknown.</summary>
public static class CheckClassification
{
    public static CheckResult OfRun(string? status, string? conclusion) =>
        status != "COMPLETED"
            ? CheckResult.Pending
            : conclusion switch
            {
                "SUCCESS" => CheckResult.Passed,
                "NEUTRAL" or "SKIPPED" => CheckResult.Acceptable,
                "FAILURE" or "CANCELLED" or "TIMED_OUT" or "ACTION_REQUIRED" or "STARTUP_FAILURE" or "STALE" => CheckResult.Failed,
                _ => CheckResult.Unknown,
            };

    public static CheckResult OfContext(string? state) => state switch
    {
        "SUCCESS" => CheckResult.Passed,
        "PENDING" or "EXPECTED" => CheckResult.Pending,
        "FAILURE" or "ERROR" => CheckResult.Failed,
        _ => CheckResult.Unknown,
    };
}
