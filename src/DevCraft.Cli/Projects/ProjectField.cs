namespace DevCraft.Cli.Projects;

/// <summary>One text field of the Project record: its JSON key, its label and its hand-back file name (AN-10).</summary>
public sealed record ProjectField(string Key, string Label, string HandbackFile);
