using DevCraft.Core.Api.Contracts;

namespace DevCraft.Cli.Settings;

/// <summary>
/// A terminal as the settings screens list it: name, id, a warning when its window may stay open, and a note when Open
/// in Terminal cannot use it; and the VS Code installs line.
/// </summary>
public static class TerminalLabel
{
    public static string For(TerminalInfo terminal)
    {
        List<string> notes = [terminal.Id];
        if (terminal.Close == "Limited")
        {
            notes.Add("window may stay open");
        }

        if (terminal.FolderSupported == false)
        {
            notes.Add("no Open in Terminal");
        }

        return $"{terminal.Name} ({string.Join(", ", notes)})";
    }

    /// <summary>The VS Code installs line shared by Rescan and the settings form (WI-143 R1.7).</summary>
    public static string Editors(DevCraft.Core.Launching.EditorListing listing) =>
        listing.Items.Count == 0
            ? listing.Message ?? "No Visual Studio Code installation was found."
            : "VS Code installs: " + string.Join(", ", listing.Items.Select(e => $"{e.Name} [{e.Id}]" + (e.Message is null ? "" : $" ({e.Message})"))) + ".";
}
