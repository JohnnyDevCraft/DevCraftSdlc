using System.Text;

namespace DevCraft.Core.FeatureReads;

/// <summary>
/// How large a bounded Feature read may be (WI-8 D1). The unit is UTF-8 bytes of the MCP tool text an agent receives,
/// <c>"HTTP {status} {reason}\n\n" + body</c>. 40,000 bytes is below what Codex shows without cutting the middle and
/// what Claude Code shows inline, and far below <c>DevCraftMcpServer.BodyLimit</c>.
/// </summary>
public static class ResponseBudget
{
    public const int MaxToolTextBytes = 40_000;

    /// <summary>The name of the budget's unit, as the API reports it.</summary>
    public const string Unit = "utf8-bytes";

    /// <summary>The MCP tool text an agent receives for a response.</summary>
    public static string ToolText(int status, string? reason, string body) => $"HTTP {status} {reason}\n\n{body}";

    /// <summary>UTF-8 bytes of the tool text for a response.</summary>
    public static int ToolTextBytes(int status, string? reason, string body) => Encoding.UTF8.GetByteCount(ToolText(status, reason, body));

    /// <summary>True when the response's tool text is within <see cref="MaxToolTextBytes"/>.</summary>
    public static bool Fits(int status, string? reason, string body) => ToolTextBytes(status, reason, body) <= MaxToolTextBytes;

    /// <summary>True when a 200 OK body is within the budget: what every bounded endpoint answers with.</summary>
    public static bool Fits(string body) => Fits(200, "OK", body);
}
