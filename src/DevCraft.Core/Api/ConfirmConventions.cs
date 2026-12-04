using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace DevCraft.Core.Api;

/// <summary>
/// Which field each confirmable endpoint reads, and the send, ask, resend loop (Beta 12 TASK-006). Complete is always
/// sent unconfirmed first, because a confirmed call skips the merge check.
/// </summary>
public static partial class ConfirmConventions
{
    private static readonly (string Method, Regex Route, ConfirmField Field)[] Table =
    [
        ("POST", FeatureComplete(), ConfirmField.Confirmed),
        ("POST", FeatureMove(), ConfirmField.Confirmed),
        ("POST", RepoReset(), ConfirmField.ConfirmedWithExpectedFeatureIds),
        ("PUT", WorkItem(), ConfirmField.ConfirmProjects),
        ("POST", WorkItemLinks(), ConfirmField.Confirm),
        ("PUT", WorkItemLink(), ConfirmField.Confirm),
        ("DELETE", WorkItemLink(), ConfirmField.QueryConfirm),
    ];

    /// <summary>The confirm field of an endpoint, or null when it never asks.</summary>
    public static ConfirmField? For(HttpMethod method, string path)
    {
        var route = path.Split('?')[0];
        foreach (var (verb, pattern, field) in Table)
        {
            if (string.Equals(verb, method.Method, StringComparison.OrdinalIgnoreCase) && pattern.IsMatch(route))
            {
                return field;
            }
        }

        return null;
    }

    /// <summary>The path to send, with <c>?confirm=true</c> added for the query convention.</summary>
    public static string Path(ConfirmField field, string path, bool confirmed)
    {
        if (field != ConfirmField.QueryConfirm || !confirmed)
        {
            return path;
        }

        return path + (path.Contains('?') ? "&" : "?") + "confirm=true";
    }

    /// <summary>A copy of the body with the endpoint's confirm field set.</summary>
    public static JsonObject? Body(ConfirmField field, JsonObject? body, bool confirmed, IReadOnlyList<Guid>? expectedFeatureIds = null)
    {
        if (field == ConfirmField.QueryConfirm)
        {
            return body;
        }

        var copy = body?.DeepClone().AsObject() ?? new JsonObject();
        switch (field)
        {
            case ConfirmField.Confirmed:
                copy["confirmed"] = confirmed;
                break;
            case ConfirmField.ConfirmedWithExpectedFeatureIds:
                copy["confirmed"] = confirmed;
                copy["expectedFeatureIds"] = new JsonArray((expectedFeatureIds ?? []).Select(id => (JsonNode)JsonValue.Create(id)).ToArray());
                break;
            case ConfirmField.ConfirmProjects:
                copy["confirmProjects"] = confirmed;
                break;
            case ConfirmField.Confirm:
                copy["confirm"] = confirmed;
                break;
        }

        return copy;
    }

    /// <summary>
    /// Sends unconfirmed; when the service asks, shows its warning to the operator once and resends confirmed. A "no"
    /// returns <see cref="ApiResultKind.Declined"/> and nothing changes.
    /// </summary>
    public static async Task<ApiResult> SendWithConfirmation(Func<bool, Task<ApiResult>> send, Func<string, bool> askOperator)
    {
        var first = await send(false);
        if (first.Kind != ApiResultKind.NeedsConfirmation)
        {
            return first;
        }

        if (!askOperator(first.Message ?? "Confirm?"))
        {
            return first with { Kind = ApiResultKind.Declined };
        }

        return await send(true);
    }

    [GeneratedRegex(@"^/api/features/[^/]+/complete$")]
    private static partial Regex FeatureComplete();

    [GeneratedRegex(@"^/api/features/[^/]+/move$")]
    private static partial Regex FeatureMove();

    [GeneratedRegex(@"^/api/repos/[^/]+/reset$")]
    private static partial Regex RepoReset();

    [GeneratedRegex(@"^/api/workitems/[0-9a-fA-F-]{36}$")]
    private static partial Regex WorkItem();

    [GeneratedRegex(@"^/api/workitems/[^/]+/projects$")]
    private static partial Regex WorkItemLinks();

    [GeneratedRegex(@"^/api/workitems/[^/]+/projects/[^/]+$")]
    private static partial Regex WorkItemLink();
}
