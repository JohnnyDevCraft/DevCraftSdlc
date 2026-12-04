namespace DevCraft.Core.Api.Contracts;

public sealed record WorkItemProjectLink(Guid ProjectId, string Name, bool Writes, string AddedBy, bool ChangedByAgent);
