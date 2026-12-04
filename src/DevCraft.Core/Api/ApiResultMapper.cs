using System.Text.Json;
using System.Text.Json.Nodes;

namespace DevCraft.Core.Api;

/// <summary>The only place that turns an HTTP status and body into an <see cref="ApiResult"/> (Research Topic 1).</summary>
public static class ApiResultMapper
{
    /// <summary>Maps one response; <paramref name="method"/> tells whether an unanswered request may have changed something.</summary>
    public static ApiResult Map(ApiResponse response, HttpMethod? method = null)
    {
        if (response.StatusCode is not { } status)
        {
            return new ApiResult(ApiResultKind.Unreachable, response.FailureMessage ?? "The DevCraft service did not answer.")
            {
                Failure = response.Failure,
                MayHaveApplied = response.Failure is ApiFailure.Timeout or ApiFailure.Interrupted
                    && method is not null && method != HttpMethod.Get && method != HttpMethod.Head,
            };
        }

        var json = TryParse(response.Body);
        var warning = Text(json, "warning");
        var error = Text(json, "error");
        ApiResult Result(ApiResultKind kind, string? message) => new(kind, message, status, response.Body);

        return status switch
        {
            >= 200 and < 300 when warning is not null => Result(ApiResultKind.OkWithNote, warning),
            >= 200 and < 300 => Result(ApiResultKind.Ok, null),
            400 => Result(ApiResultKind.BadInput, error ?? Fallback(response)),
            401 => Result(ApiResultKind.Unauthorized, "The DevCraft service refused the API token. Check that the CLI and the service use the same data folder."),
            404 => Result(ApiResultKind.NotFound, error ?? "Not found."),
            // Some actions answer 409 for an unknown id where others answer 404; both mean the record is gone.
            409 when warning is not null => Result(ApiResultKind.NeedsConfirmation, warning),
            409 when error is not null && error.EndsWith("not found.", StringComparison.OrdinalIgnoreCase) => Result(ApiResultKind.NotFound, error),
            409 => Result(ApiResultKind.Refused, error ?? Fallback(response)),
            502 => Result(ApiResultKind.LaunchFailed, error ?? Fallback(response)),
            _ => Result(ApiResultKind.Refused, error ?? Fallback(response)),
        };
    }

    private static string Fallback(ApiResponse response) =>
        $"HTTP {response.StatusCode} {response.ReasonPhrase}".Trim();

    private static JsonObject? TryParse(string body)
    {
        if (string.IsNullOrWhiteSpace(body) || body.TrimStart()[0] != '{')
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(body) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Text(JsonObject? json, string name) =>
        json?[name] is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text) ? text : null;
}
