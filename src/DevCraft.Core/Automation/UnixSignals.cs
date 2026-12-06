namespace DevCraft.Core.Automation;

/// <summary>The POSIX signal numbers DevCraft sends to processes it owns. The same on Linux and macOS.</summary>
public static class UnixSignals
{
    public const int Hangup = 1;
    public const int Kill = 9;
    public const int Terminate = 15;
}
