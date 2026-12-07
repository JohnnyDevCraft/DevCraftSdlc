using DevCraft.Core.FeatureReads;

namespace DevCraft.Service.Endpoints;

/// <summary>Maps a bounded read's outcome to HTTP: 200 with the value, 404 or 400 with <c>{ error, detail }</c>.</summary>
internal static class ReadResults
{
    public static IResult From<T>(ReadResult<T> result) => result.Failure switch
    {
        ReadFailure.NotFound => Results.NotFound(new { error = result.Error, detail = result.Detail }),
        ReadFailure.Invalid => Results.BadRequest(new { error = result.Error, detail = result.Detail }),
        _ => Results.Ok(result.Value),
    };

    public static IResult Bad(string detail) => Results.BadRequest(new { error = ReadResult<object>.InvalidRequest, detail });
}
