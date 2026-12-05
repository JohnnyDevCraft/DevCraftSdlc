using System.Text.RegularExpressions;
using DevCraft.Core.Logging;
using DevCraft.Core.Secrets;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Cleans error text before it is shown in Manager status or sent to Manager as <c>LastError</c> or <c>CleanupError</c>
/// (R18): URL credentials are masked, the data folder and home folders become placeholders, and the service-log
/// redaction (tokens, codes, verifiers, passwords) is applied.
/// </summary>
public sealed partial class ManagerErrorRedactor
{
    public const string HomePlaceholder = "<home>";
    public const string DataFolderPlaceholder = "<data-folder>";

    private readonly string? _homeFolder;
    private readonly string? _dataFolder;

    public ManagerErrorRedactor(string homeFolder, string dataFolder)
    {
        _homeFolder = Normalize(homeFolder);
        _dataFolder = Normalize(dataFolder);
    }

    public string? Redact(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        text = UrlCredentials.MaskInText(text);
        text = ReplaceFolder(text, _dataFolder, DataFolderPlaceholder);
        text = ReplaceFolder(text, _homeFolder, HomePlaceholder);
        text = UserHomePattern().Replace(text, HomePlaceholder);
        return ServiceLogRedactor.Redact(text, []);
    }

    private static string ReplaceFolder(string text, string? folder, string placeholder) =>
        folder is null
            ? text
            : text.Replace(folder, placeholder, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    /// <summary>The folder without trailing separators; null when it is empty or a root, which would match too much.</summary>
    private static string? Normalize(string folder)
    {
        var trimmed = folder.Trim().TrimEnd('/', '\\');
        return trimmed.Length <= 1 || (trimmed.Length == 2 && trimmed[1] == ':') ? null : trimmed;
    }

    /// <summary>Any user's home folder on macOS, Linux or Windows, for paths that do not belong to this user.</summary>
    [GeneratedRegex(@"(?i)(?:/Users/|/home/|\b[A-Z]:\\Users\\)[^/\\\s""'<>:]+")]
    private static partial Regex UserHomePattern();
}
