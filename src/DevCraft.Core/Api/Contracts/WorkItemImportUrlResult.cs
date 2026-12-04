namespace DevCraft.Core.Api.Contracts;

/// <summary><c>POST /api/workitems/import-url</c>: the new Work Item and the import run started for it.</summary>
public sealed record WorkItemImportUrlResult(Guid WorkItemId, Guid RunId);
