namespace DevCraft.Core.ServiceControl;

public sealed record ServiceStatus(ServiceState State, string? Detail = null);
