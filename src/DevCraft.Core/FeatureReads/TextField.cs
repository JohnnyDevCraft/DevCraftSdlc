namespace DevCraft.Core.FeatureReads;

/// <summary>
/// A text field of the Work Item: its served length and resource path, and its <see cref="Content"/> only when the
/// bootstrap had room for it. A null content means "read it from <see cref="Path"/>", never "empty".
/// </summary>
public sealed record TextField(string Name, int ContentLength, string Path, string? Content);
