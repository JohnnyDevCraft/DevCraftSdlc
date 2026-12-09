using DevCraft.Core.Domain;

namespace DevCraft.Core.Api.Contracts;

/// <summary>A saved Feature document: its ID, length and revision, never its contents again (WI-132 R5.3).</summary>
public sealed record DocSavedResponse(Guid Id, FileType Type, int ContentLength, string Revision);
