using System.Text.RegularExpressions;
using DevCraft.Core.ManagerSync;

namespace DevCraft.Core.Automation;

/// <summary>
/// Makes an agent's last message safe to save on the Feature log (WI-133 R6.3, TASK-039): Manager sync's redaction
/// (credentials in URLs, token parameters, bearer and authorization values, passwords), the DevCraft API token and the
/// well-known API key shapes are masked, and the text is cut to a readable length.
/// </summary>
public static partial class LastMessageSanitizer
{
    public const int MaxLength = 2000;

    public static string? Sanitize(string? text, IEnumerable<string> secrets)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var safe = ManagerSyncContentRedactor.RedactText(text.Trim()) ?? "";
        safe = Logging.ServiceLogRedactor.Redact(safe, secrets);
        safe = ApiKeyPattern().Replace(safe, "***");
        return safe.Length <= MaxLength ? safe : safe[..MaxLength] + " [cut]";
    }

    /// <summary>Anthropic, OpenAI, GitHub, Slack and AWS access key shapes.</summary>
    [GeneratedRegex(@"\b(?:sk-[A-Za-z0-9_\-]{16,}|gh[pousr]_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]{20,}|xox[abprs]-[A-Za-z0-9\-]{10,}|AKIA[0-9A-Z]{16})")]
    private static partial Regex ApiKeyPattern();
}
