namespace DevCraft.Core.Api;

/// <summary>
/// The outcome of one API call. <see cref="Message"/> is the service's <c>warning</c> or <c>error</c> text (or a
/// transport message), never containing the token. <see cref="Body"/> is the raw response text.
/// </summary>
public record ApiResult(ApiResultKind Kind, string? Message = null, int? StatusCode = null, string Body = "")
{
    public bool IsSuccess => Kind is ApiResultKind.Ok or ApiResultKind.OkWithNote;

    /// <summary>Why no answer arrived, when <see cref="Kind"/> is <see cref="ApiResultKind.Unreachable"/>.</summary>
    public ApiFailure Failure { get; init; }

    /// <summary>
    /// True when a request that changes something (anything but GET) was sent and no answer arrived, so the service
    /// may already have applied it. Such a call must not be resent automatically.
    /// </summary>
    public bool MayHaveApplied { get; init; }

    public ApiResult<T> As<T>(T? value) =>
        new(Kind, Message, value, StatusCode, Body) { Failure = Failure, MayHaveApplied = MayHaveApplied };
}
