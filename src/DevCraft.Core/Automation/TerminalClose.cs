namespace DevCraft.Core.Automation;

/// <summary>How DevCraft can close a terminal's window once the run's session ends (Spec R3.4, R5.4).</summary>
public enum TerminalClose
{
    /// <summary>The window closes by itself when its script exits.</summary>
    OnExit,

    /// <summary>The window stays open; DevCraft closes it by its tty or window id.</summary>
    ByHandle,

    /// <summary>DevCraft tries to close the window but cannot guarantee it; it may stay open.</summary>
    Limited,
}
