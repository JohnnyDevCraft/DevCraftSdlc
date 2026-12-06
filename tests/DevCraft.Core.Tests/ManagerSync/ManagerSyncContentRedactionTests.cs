using DevCraft.Core.ManagerSync;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>
/// Security review finding 3: secrets pasted into Feature logs and documents, and token query parameters in synced URLs,
/// are redacted before upload; a document's content hash is taken over the text actually sent (R18).
/// </summary>
public class ManagerSyncContentRedactionTests
{
    private const string Pasted =
        "error: failed to push to 'https://ghp_abc123@github.com/o/r.git'\n" +
        "Authorization: Bearer eyJhbGciOiJIUzI1NiJ9.payload.sig\n" +
        "curl https://gitlab.example.com/api?private_token=glpat-xyz";

    private readonly ManagerSyncGraph _graph = new();
    private readonly ManagerSyncMapper _mapper = ManagerSyncGraph.Mapper();

    [Fact]
    public void LogContentIsRedacted()
    {
        _graph.Log.Content = Pasted;

        var content = _mapper.Map(_graph.Log).Content;

        AssertRedacted(content);
        Assert.Contains("error: failed to push to", content);
    }

    [Fact]
    public void DocumentContentsAreRedactedAndHashedAsSent()
    {
        _graph.Doc.Contents = Pasted;

        var dto = _mapper.Map(_graph.Doc);

        AssertRedacted(dto.Contents);
        Assert.Equal(ManagerSyncCanonicalJson.ContentHash(dto.Contents!), dto.ContentHash);
    }

    [Fact]
    public void SyncedUrlsLoseTokenParameters()
    {
        _graph.WorkItem.ExternalUrl = "https://dev.azure.com/org/_workitems/1?access_token=t0k";
        _graph.Feature.PullRequestUrl = "https://gitlab.example.com/o/r/-/merge_requests/3?private_token=glpat-xyz";
        _graph.Project.RemoteRepoUrl = "https://h.example/o/r.git?token=t0k";

        Assert.Equal("https://dev.azure.com/org/_workitems/1", _mapper.Map(_graph.WorkItem).ExternalUrl);
        Assert.Equal("https://gitlab.example.com/o/r/-/merge_requests/3", _mapper.Map(_graph.Feature).PullRequestUrl);
        Assert.Equal("https://h.example/o/r.git", _mapper.Map(_graph.Project).RemoteRepoUrl);
    }

    private static void AssertRedacted(string? text)
    {
        Assert.NotNull(text);
        Assert.DoesNotContain("ghp_abc123", text);
        Assert.DoesNotContain("eyJhbGciOiJIUzI1NiJ9", text);
        Assert.DoesNotContain("glpat-xyz", text);
    }
}
