namespace DevCraft.Core.Api;

/// <summary>
/// The outcome of one API call. <see cref="Message"/> is the service's <c>warning</c> or <c>error</c> text (or a
/// transport message), never containing the token. <see cref="Body"/> is the raw response text.
/// </summary>
public record ApiResult(ApiResultKind Kind, string? Message = null, int? StatusCode = null, string Body = "")
{
    public bool IsSuccess => Kind is ApiResultKind.Ok or ApiResultKind.OkWithNote;

    public ApiResult<T> As<T>(T? value) => new(Kind, Message, value, StatusCode, Body);
}
