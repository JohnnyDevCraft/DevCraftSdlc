namespace DevCraft.Core.Automation;

/// <summary>Closes one run's terminal window by the handle it recorded (macOS Terminal and iTerm2, by tty).</summary>
public interface IWindowCloser
{
    /// <summary>Closes only the window that matches the identity's handle; throws when it could not.</summary>
    void Close(SessionIdentity identity);
}
