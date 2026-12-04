namespace DevCraft.Cli.Settings;

/// <summary>Opens a URL in the operator's default browser (a seam so tests never start a browser).</summary>
public interface IBrowserLauncher
{
    /// <summary>Returns false when no browser could be started; the caller has already printed the URL.</summary>
    bool Open(string url);
}
