using DevCraft.Core.Workflow.AutoMerge;

namespace DevCraft.Service;

/// <summary>The stored service switch as the running service holds it (WI-145 R2, R3).</summary>
public sealed class ServiceAutoMergeSwitch(ServiceEnvironment environment) : IAutoMergeSwitch
{
    public bool Enabled => environment.Config.Automation.AutoMergeEnabled;
}
