namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// The answer of <c>POST /api/library/import-v1</c> and <c>POST /api/library/import-repo</c>. Fields one of them does
/// not send stay null (R6.6: show each counter as the result provides it).
/// </summary>
public sealed record LibraryImportResponse(
    string? Source = null,
    string? ProfileFolder = null,
    bool? FromCatalog = null,
    int? Added = null,
    int? Updated = null,
    int? Unchanged = null,
    int? Skipped = null,
    int? LocallyModified = null,
    int? Failed = null,
    List<LibraryImportKindCounts>? Kinds = null,
    List<LibraryImportItemView>? Items = null,
    List<string>? Errors = null);
