namespace DevCraft.Core.Api.Contracts;

/// <summary>A Project linked to a Work Item, as the list row carries it (Beta 12 R3.3).</summary>
public sealed record WorkItemSummaryProject(Guid ProjectId, string Name, bool Writes);
