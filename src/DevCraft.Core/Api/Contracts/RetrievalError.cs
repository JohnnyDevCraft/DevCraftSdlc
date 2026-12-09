namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// A retrieval refused (WI-132 R2.8, R2.9): a short code, what went wrong, and what to read again when the request was
/// stale. Always under the notice limit.
/// </summary>
public sealed record RetrievalError(string Code, string Error, string? Reread = null);
