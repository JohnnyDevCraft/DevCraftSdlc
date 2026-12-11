using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Git;
using DevCraft.Core.Workflow;
using DevCraft.Service.Operations;

namespace DevCraft.Service.Endpoints;

/// <summary>
/// HTTP for Merge Locally and Recheck (WI-143 R10): 200 for Merged and MergedManually; 409 for the preview (a warning to
/// confirm, like every other confirmation), a refusal and a failure; 403 for a Manager directive; 404 for a missing Feature.
/// </summary>
internal static class MergeLocallyResults
{
    public static IResult From(MergeLocallyResult result)
    {
        if (result.Failure == OperationFailure.NotFound)
        {
            return ApiResults.NotFound("Feature");
        }

        if (result.Failure == OperationFailure.Forbidden || result.Outcome is null)
        {
            return Results.Json(new { ok = false, error = result.Error }, statusCode: StatusCodes.Status403Forbidden);
        }

        var outcome = result.Outcome;
        var ok = outcome.Kind is LocalMergeOutcomeKind.Merged or LocalMergeOutcomeKind.MergedManually;
        var preview = outcome.Kind == LocalMergeOutcomeKind.Preview;
        var target = outcome.Target;
        var response = new MergeLocallyResponse(
            ok,
            outcome.Kind.ToString(),
            outcome.Message,
            preview ? outcome.Message : null,
            ok || preview ? null : outcome.Message,
            preview ? nameof(ConfirmationReasons.MergeLocallyPreview) : null,
            target is null ? null : new MergeLocallyPreview(target.Path, target.FeatureBranch, target.BaseBranch, target.ReviewedCommit, target.Tip, LocalMerge.Method, true),
            outcome.Conflicts);
        return ok ? Results.Ok(response) : Results.Conflict(response);
    }
}
