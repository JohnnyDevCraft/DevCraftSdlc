using System.Text;
using System.Text.Json;

namespace DevCraft.Core.Retrieval;

/// <summary>
/// The one size budget every agent-facing response is cut to (WI-132 R5.1). Service pages and chunks are measured as
/// they will appear inside an MCP tool result, so the MCP server never has to cut them again.
/// </summary>
public static class ResponseBudget
{
    /// <summary>
    /// Largest serialized MCP tool result, in UTF-8 bytes, counting escaping and wrappers. Research measured Claude Code
    /// returning about 44,000 characters inline. Raising this above 80,000 needs an operator decision.
    /// </summary>
    public const int MaxResultBytes = 40_000;

    /// <summary>Most items in one index, manifest or collection page.</summary>
    public const int MaxPageItems = 50;

    /// <summary>Longest error, oversized notice or completion refusal, in characters; clients cut longer errors.</summary>
    public const int MaxNoticeChars = 5_000;

    /// <summary>Bytes kept free for the MCP status line, the JSON-RPC envelope and the tool result wrapper.</summary>
    public const int McpEnvelopeAllowanceBytes = 1_024;

    /// <summary>Text fields longer than this many characters become a required retrieval reference.</summary>
    public const int InlineTextThreshold = 2_000;

    /// <summary>Longest log or resource preview, in characters.</summary>
    public const int PreviewChars = 200;

    private static readonly JsonSerializerOptions Wire = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>
    /// The size a service body takes inside an MCP tool result: the body escaped as a JSON string the way the MCP
    /// server writes it, plus the fixed envelope allowance.
    /// </summary>
    public static int McpSize(string body) =>
        Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(body, Wire)) + McpEnvelopeAllowanceBytes;

    /// <summary>Whether a service body fits the budget once placed in an MCP tool result.</summary>
    public static bool Fits(string body, int budgetBytes = MaxResultBytes) => McpSize(body) <= budgetBytes;
}
