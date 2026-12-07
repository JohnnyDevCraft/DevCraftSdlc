using DevCraft.Core.Api;
using DevCraft.Core.Automation;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.FeatureReads;

/// <summary>
/// The text the bounded read paths serve for stored content (WI-8 TASK-108, D13): Manager-origin text wrapped in the
/// untrusted-input delimiter, then the installation token replaced with <c>[redacted]</c>. Lengths, previews, offsets
/// and chunks all refer to this text, so a token can never be split across two chunks.
/// </summary>
public static class ServedText
{
    public static string For(string? content, string? origin, string? token)
    {
        var text = origin == LogAuthor.ManagerOrigin ? RemoteInstructionText.Wrap(content) : content ?? "";
        return DevCraftApiConnection.Redact(text, token);
    }
}
