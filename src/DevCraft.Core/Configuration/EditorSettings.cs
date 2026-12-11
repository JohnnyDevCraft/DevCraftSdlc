namespace DevCraft.Core.Configuration;

/// <summary>The editor Open in VS Code uses (WI-143 R1.5). Read on every launch, so a change needs no restart.</summary>
public class EditorSettings
{
    public VsCodeSelection VsCode { get; set; } = new();
}
