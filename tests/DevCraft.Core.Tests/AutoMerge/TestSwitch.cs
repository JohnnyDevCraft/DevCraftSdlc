using DevCraft.Core.Workflow.AutoMerge;

namespace DevCraft.Core.Tests.AutoMerge;

internal sealed class TestSwitch : IAutoMergeSwitch
{
    public bool Enabled { get; set; }
}
