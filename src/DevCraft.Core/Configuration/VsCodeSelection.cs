namespace DevCraft.Core.Configuration;

/// <summary>The chosen VS Code install: its discovery id and the path it had, kept to report it when it disappears.</summary>
public class VsCodeSelection
{
    /// <summary>Empty means the first install found.</summary>
    public string Id { get; set; } = "";

    public string Path { get; set; } = "";
}
