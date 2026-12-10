namespace DevCraft.Core.Speech;

/// <summary>Picks the native backend for the running operating system (WI-140 TASK-064).</summary>
public static class SpeechBackendFactory
{
    public static ISpeechBackend ForCurrentPlatform(ISpeechProcess process) =>
        OperatingSystem.IsMacOS() ? new MacSayBackend(process)
        : OperatingSystem.IsWindows() ? new WindowsSapiBackend(process)
        : OperatingSystem.IsLinux() ? new LinuxSpeechDispatcherBackend(process)
        : new UnavailableSpeechBackend("This operating system has no supported speech backend.");
}
