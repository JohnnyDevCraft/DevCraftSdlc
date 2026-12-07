namespace DevCraft.Core.FeatureReads;

/// <summary>
/// A resource the agent can read in chunks from <see cref="Path"/>: a Feature doc, a Project document field, a linked
/// standard, architecture or governance item, or one of the agent's skills. <see cref="ContentLength"/> is the served
/// text's length in UTF-16 units.
/// </summary>
public sealed record ManifestEntry(string Kind, string Id, string Name, int ContentLength, string Path);
