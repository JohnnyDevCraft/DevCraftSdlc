namespace DevCraft.Core.Launching;

/// <summary>Starts a program on the service's machine without waiting for it (WI-143 R1.9, R1.11). Tests replace it with a recorder.</summary>
public interface IDetachedLauncher
{
    LaunchResult Start(DetachedLaunch launch);
}
