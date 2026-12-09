using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Retrieval;

namespace DevCraft.Service.Operations.Retrieval;

/// <summary>HTTP results for retrieval endpoints, written with the options the budget measures with.</summary>
public static class RetrievalResults
{
    public static IResult Ok<T>(T value) => Results.Json(value, RetrievalJson.Options);

    public static IResult NotFound(string error) =>
        Results.Json(new RetrievalError("not_found", error), RetrievalJson.Options, statusCode: StatusCodes.Status404NotFound);

    public static IResult Bad(string error) =>
        Results.Json(new RetrievalError("bad_request", error), RetrievalJson.Options, statusCode: StatusCodes.Status400BadRequest);

    /// <summary>A stale cursor, chunk or revision: says what to read again (WI-132 R2.8).</summary>
    public static IResult Stale(string error, string reread) =>
        Results.Json(new RetrievalError("stale", error, reread), RetrievalJson.Options, statusCode: StatusCodes.Status409Conflict);

    public static IResult Conflict(string code, string error, string? reread = null) =>
        Results.Json(new RetrievalError(code, error, reread), RetrievalJson.Options, statusCode: StatusCodes.Status409Conflict);
}
