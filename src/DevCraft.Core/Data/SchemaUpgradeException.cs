namespace DevCraft.Core.Data;

/// <summary>A schema upgrade step failed. Names the version range and the step so the failure can be reported in one line.</summary>
public sealed class SchemaUpgradeException(int fromVersion, int targetVersion, string step, Exception inner)
    : Exception($"Database upgrade from schema version {fromVersion} to {targetVersion} failed at {step}: {inner.Message}", inner)
{
    public int FromVersion { get; } = fromVersion;

    public int TargetVersion { get; } = targetVersion;

    public string Step { get; } = step;
}
