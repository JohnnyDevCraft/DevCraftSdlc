namespace DevCraft.Core.Api;

/// <summary>An <see cref="ApiResult"/> with the response body read as <typeparamref name="T"/> when the call succeeded.</summary>
public sealed record ApiResult<T>(ApiResultKind Kind, string? Message, T? Value, int? StatusCode = null, string Body = "")
    : ApiResult(Kind, Message, StatusCode, Body);
