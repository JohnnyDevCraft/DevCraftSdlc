namespace DevCraft.Core.Workflow.AutoMerge;

/// <summary>
/// The service-wide automatic merge switch (WI-145 R2), read live on every use: a change applies without a restart, so it
/// is never part of <see cref="Automation.AutomationOptions"/>.
/// </summary>
public interface IAutoMergeSwitch
{
    bool Enabled { get; }
}
