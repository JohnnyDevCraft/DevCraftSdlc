using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Workflow;
using DevCraft.Service.Operations;

namespace DevCraft.Service.Endpoints;

internal static class ApiResults
{
    public static IResult From(WorkflowResult result) => result switch
    {
        { Ok: true, Warning: null } => Results.Ok(new { ok = true }),
        { Ok: true } => Results.Ok(new { ok = true, warning = result.Warning }),
        { Warning: not null } => Results.Conflict(new { ok = false, warning = result.Warning }),
        _ => Results.Conflict(new { ok = false, error = result.Error }),
    };

    /// <summary>A shared operation's result: 404 for a missing target, 400 for an incomplete request, else as the workflow result.</summary>
    public static IResult From(OperationResult result) => result.Failure switch
    {
        OperationFailure.NotFound => Results.NotFound(new { error = result.Result.Error }),
        OperationFailure.Invalid => Bad(result.Result.Error!),
        OperationFailure.Forbidden => Results.Json(new { ok = false, error = result.Result.Error }, statusCode: StatusCodes.Status403Forbidden),
        _ => From(result.Result),
    };

    public static IResult NotFound(string what) => Results.NotFound(new { error = $"{what} not found." });

    public static IResult Bad(string error) => Results.BadRequest(new { error });
}

