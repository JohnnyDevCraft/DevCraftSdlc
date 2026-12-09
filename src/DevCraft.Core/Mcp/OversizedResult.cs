using System.Text.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Retrieval;

namespace DevCraft.Core.Mcp;

/// <summary>
/// The structured text the MCP server returns when an API response does not fit the budget (WI-132 R5.2-R5.4). It is
/// always valid JSON and always says it is incomplete; it is never a raw prefix of the body.
/// </summary>
public static class OversizedResult
{
    private static readonly JsonSerializerOptions Wire = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>One chunk of a cached GET body, with the continuation for the next one when it is not the last.</summary>
    public static string Chunk(ContinuationEntry entry, string key, int offset)
    {
        string Serialize(TextChunk chunk) => Notice(entry, key, chunk).ToJsonString(Wire);
        var chunk = TextChunker.Slice(entry.Body, offset, Serialize);
        return Serialize(chunk);
    }

    private static JsonObject Notice(ContinuationEntry entry, string key, TextChunk chunk) => new()
    {
        ["status"] = entry.Status,
        ["reason"] = entry.Reason,
        ["complete"] = chunk.Complete,
        ["totalBytes"] = System.Text.Encoding.UTF8.GetByteCount(entry.Body),
        ["totalLength"] = chunk.TotalLength,
        ["revision"] = chunk.Revision,
        ["offset"] = chunk.Offset,
        ["nextOffset"] = chunk.NextOffset,
        ["continuation"] = chunk.Complete ? null : $"{key}:{chunk.NextOffset}",
        ["next"] = chunk.Complete
            ? "This is the last chunk. Join the body of every chunk in order to get the full response."
            : $"The response is incomplete. Call devcraft_request again with path {entry.Path} and continuation set to the value above; join the body of every chunk in order.",
        ["body"] = chunk.Text,
    };

    /// <summary>A write that succeeded but answered with a body too large to return: it was applied, so do not repeat it.</summary>
    public static string Applied(string method, string path, int status, string reason, string body) => new JsonObject
    {
        ["applied"] = true,
        ["complete"] = false,
        ["status"] = status,
        ["reason"] = reason,
        ["totalBytes"] = System.Text.Encoding.UTF8.GetByteCount(body),
        ["followUp"] = method is "PUT" or "PATCH" ? path : null,
        ["next"] = $"The {method} was applied (HTTP {status}); do not repeat it. Its response was too large to return; read the resource with a GET request if you need it.",
    }.ToJsonString(Wire);

    /// <summary>An error response too large to return: status, size and the start of the body, under the notice limit.</summary>
    public static string Error(string method, string path, int status, string reason, string body)
    {
        JsonObject Build(int head) => new()
        {
            ["status"] = status,
            ["reason"] = reason,
            ["complete"] = false,
            ["totalBytes"] = System.Text.Encoding.UTF8.GetByteCount(body),
            ["bodyStart"] = Head(body, head),
            ["next"] = $"{method} {path} failed with HTTP {status}; only the start of its body is shown.",
        };

        for (var head = 2_000; ; head /= 2)
        {
            var text = Build(head).ToJsonString(Wire);
            if (text.Length < ResponseBudget.MaxNoticeChars || head == 0)
            {
                return text;
            }
        }
    }

    /// <summary>An oversized Feature detail read: point the agent at the manifest and log index, never generic chunks.</summary>
    public static string FeatureDetail(Guid featureId, int status, string reason, string body) => new JsonObject
    {
        ["status"] = status,
        ["reason"] = reason,
        ["complete"] = false,
        ["totalBytes"] = System.Text.Encoding.UTF8.GetByteCount(body),
        ["manifest"] = $"/api/features/{featureId}/context",
        ["logs"] = $"/api/features/{featureId}/logs",
        ["next"] = "The Feature detail is too large to return. Read the Feature through its manifest and log index instead: GET the manifest, follow every required collection and resource URL, and page the log index for history.",
    }.ToJsonString(Wire);

    /// <summary>An unknown, expired or evicted continuation: repeat the original request (WI-132 D3).</summary>
    public static string Stale(string path) => new JsonObject
    {
        ["complete"] = false,
        ["error"] = "stale_continuation",
        ["next"] = $"This continuation is unknown or has expired, so no chunk was returned; repeat the original request ({path}) without continuation and read it again from the first chunk.",
    }.ToJsonString(Wire);

    private static string Head(string text, int length)
    {
        if (text.Length <= length)
        {
            return text;
        }

        return length > 0 && char.IsHighSurrogate(text[length - 1]) ? text[..(length - 1)] : text[..length];
    }
}
