using DevCraft.Core.Automation;

namespace DevCraft.Core.Tests;

/// <summary>TASK-066: the generated API reference describes the optional folder body of the library import.</summary>
public class ApiReferenceLibraryImportTests
{
    [Fact]
    public void DescribesFolderBodyAndGitHubOnlyRepoImport()
    {
        var text = ApiReferenceWriter.Render("http://127.0.0.1:5517", "/data/api-token", [new("POST", "/api/library/import-v1")]);

        Assert.Contains("`POST /api/library/import-v1` with an optional `{\"folder\":", text, StringComparison.Ordinal);
        Assert.Contains("no body imports the default profile", text, StringComparison.Ordinal);
        Assert.Contains("`POST /api/library/import-repo` with `{\"url\":", text, StringComparison.Ordinal);
        Assert.Contains("GitHub only", text, StringComparison.Ordinal);
    }
}
