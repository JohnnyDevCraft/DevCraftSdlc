namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// A page of the held list (WI-151 TASK-102). <see cref="NextCursor"/> is null on the last page. <see cref="Total"/> counts
/// every held record matching the type and kind filters; it is null when a Project, reason or text filter is used, as those
/// are only known page by page.
/// </summary>
public sealed record ManagerHeldPageView(IReadOnlyList<ManagerHeldItemView> Items, string? NextCursor, int? Total);
