namespace DevCraft.Core.Migration;

/// <summary>A Version 1 person in a storage-neutral shape, read from the flat files or from MongoDB.</summary>
public sealed record V1PersonRow(
    string? RowId,
    string FirstName,
    string LastName,
    string? Email,
    string? Phone,
    string? Relation,
    string? Status,
    string? JobTitle,
    string? AssignedTeam,
    string? Organization,
    DateTime? InactiveDate);
