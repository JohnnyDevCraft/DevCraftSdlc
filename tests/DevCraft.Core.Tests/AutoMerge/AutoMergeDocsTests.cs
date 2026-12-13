using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Tests.AutoMerge;

/// <summary>TEST-602 (WI-145 R45, R46, R48): the guide names every status, both switches and the limit; the API reference has the new run calls.</summary>
public sealed class AutoMergeDocsTests
{
    private static string Root()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder!.FullName, "Directory.Build.props")))
        {
            folder = folder.Parent;
        }

        return folder.FullName;
    }

    private static string Guide() => string.Join(' ', File.ReadAllText(Path.Combine(Root(), "docs", "auto-merge.md")).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    [Fact]
    public void TheGuideNamesEveryStatus() =>
        Assert.All(Enum.GetValues<AutoMergeStatus>().Where(s => s != AutoMergeStatus.None), s => Assert.Contains($"`{s}`", Guide()));

    [Theory]
    [InlineData("master switch")]
    [InlineData("Merge finished Features of this project automatically")]
    [InlineData("any agent that can read the token")]
    [InlineData("a person must update the branch")]
    [InlineData("merge queue")]
    public void TheGuideCoversTheSwitchesAndLimits(string text) => Assert.Contains(text, Guide());

    [Fact]
    public void TheReadmeLinksTheGuide() => Assert.Contains("docs/auto-merge.md", File.ReadAllText(Path.Combine(Root(), "README.md")));

    [Fact]
    public void TheApiReferenceListsTheNewRunCalls()
    {
        var text = ApiReferenceWriter.Render("http://127.0.0.1:1", "/t", []);

        Assert.All(["/review`", "/validation/commands`", "/validation/complete`", "never change the automatic merge switches"], part => Assert.Contains(part, text));
    }
}
