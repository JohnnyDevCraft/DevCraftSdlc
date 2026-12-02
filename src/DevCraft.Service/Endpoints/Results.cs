using DevCraft.Core.Workflow;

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

    public static IResult NotFound(string what) => Results.NotFound(new { error = $"{what} not found." });

    public static IResult Bad(string error) => Results.BadRequest(new { error });
}

public sealed record CommentRequest(string? Comment);

public sealed record ContentsRequest(string? Contents);
