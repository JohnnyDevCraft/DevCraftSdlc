namespace DevCraft.Core.Api.Contracts;

public sealed record ProjectWritesBody(bool Writes, bool Confirm = false);
