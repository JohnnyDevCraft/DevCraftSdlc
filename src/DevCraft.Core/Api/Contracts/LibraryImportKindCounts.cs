namespace DevCraft.Core.Api.Contracts;

/// <summary>What a library import did for one kind. <see cref="Skipped"/> is only in the folder import's answer.</summary>
public sealed record LibraryImportKindCounts(string Kind, int Added, int Updated, int Unchanged, int LocallyModified, int Failed, int? Skipped = null);
