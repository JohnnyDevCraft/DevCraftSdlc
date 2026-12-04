namespace DevCraft.Core.Api;

/// <summary>
/// What one HTTP call to the DevCraft service returned, with the token already removed from every text.
/// <see cref="StatusCode"/> is null when no response arrived; <see cref="Failure"/> then says why.
/// </summary>
public sealed record ApiResponse(int? StatusCode, string? ReasonPhrase, string Body, ApiFailure Failure = ApiFailure.None, string? FailureMessage = null);
