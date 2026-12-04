using System.Text.RegularExpressions;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>
/// TEST-073 for the Settings folder (TASK-106, AN-20): edits use EditFields or EditText; Spectre <c>Ask</c> appears only
/// for a single free-text prompt with no default, here only the file path to write desktop instructions to.
/// </summary>
public sealed class SettingsAskScanTests
{
    [Fact]
    public void SettingsScreensAskOnlyForFilePaths()
    {
        Regex ask = new(@"\.Ask\((?<prompt>[^;]*)\)");
        List<string> asks = [.. SourceTree.CSharp("DevCraft.Cli/Settings")
            .SelectMany(file => ask.Matches(file.Value).Select(m => $"{file.Key}: {m.Groups["prompt"].Value}"))];

        Assert.All(asks, a => Assert.Contains("File to write", a, StringComparison.Ordinal));
        Assert.Single(asks);
    }
}
