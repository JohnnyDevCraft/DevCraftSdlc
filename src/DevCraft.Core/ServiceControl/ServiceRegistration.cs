namespace DevCraft.Core.ServiceControl;

/// <summary>
/// What the service manager has on record. The label, unit name and Run value are shared by every install folder of the
/// user, so <see cref="Executable"/> tells whose service it is (null: it could not be read). <see cref="Loaded"/> means there
/// is something to stop.
/// </summary>
public sealed record ServiceRegistration(bool Loaded, string? Executable, int? Pid);
