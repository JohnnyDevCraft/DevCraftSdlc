namespace DevCraft.Service.Tests.Processes;

/// <summary>Real service processes start one at a time, so their time limits are not spent on each other.</summary>
[CollectionDefinition(Name)]
public sealed class ServiceProcessCollection
{
    public const string Name = "ServiceProcess";
}
