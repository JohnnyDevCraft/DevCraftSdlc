namespace DevCraft.Core.Api.Contracts;

/// <summary>The optional body of <c>POST /api/library/import-v1</c>: a <c>.devcraft</c> folder to import (R6.4).</summary>
public sealed record LibraryFolderImportRequest(string? Folder);
