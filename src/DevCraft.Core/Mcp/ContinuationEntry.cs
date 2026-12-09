namespace DevCraft.Core.Mcp;

/// <summary>One cached oversized response: the request path, HTTP status and body snapshot. Never a token or header.</summary>
public sealed record ContinuationEntry(string Path, int Status, string Reason, string Body, string Revision, DateTime CreatedAt);
