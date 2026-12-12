namespace DevCraft.Core.Workflow.AutoMerge;

/// <summary>The switch for an engine that was given none: off, so nothing merges by accident (WI-145 R2).</summary>
public sealed class AutoMergeSwitchOff : IAutoMergeSwitch
{
    public static readonly AutoMergeSwitchOff Instance = new();

    public bool Enabled => false;
}
