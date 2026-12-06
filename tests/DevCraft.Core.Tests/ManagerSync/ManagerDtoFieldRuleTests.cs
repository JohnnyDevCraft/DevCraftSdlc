using System.Security.Cryptography;
using System.Text;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>TEST-081: field rules (R18): excluded data absent, documents present, hashes right, URLs and errors cleaned.</summary>
public class ManagerDtoFieldRuleTests
{
    private readonly ManagerSyncGraph _graph = new();
    private readonly ManagerSyncMapper _mapper = ManagerSyncGraph.Mapper();

    [Fact]
    public void ExcludedValuesAreAbsent()
    {
        var json = AllJson();

        Assert.DoesNotContain("SECRET-DOSSIER", json);
        Assert.DoesNotContain("SECRET-INIT-PLAN", json);
        Assert.DoesNotContain("pid-zq4242", json);
        Assert.DoesNotContain(_graph.Log.AgentId!.Value.ToString(), json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("/Users/tester/copies", json);
        Assert.DoesNotContain("s3cret", json);
        Assert.DoesNotContain(":pat@", json);
        Assert.DoesNotContain(":token@", json);
        Assert.DoesNotContain(":pw@", json);
        Assert.DoesNotMatch(@"://[^/""\s*]+@", json);
    }

    [Fact]
    public void ProjectCarriesAllSevenDocuments()
    {
        var dto = _mapper.Map(_graph.Project);

        string?[] documents = [dto.Architecture, dto.Discovery, dto.Theme, dto.Design, dto.Standards, dto.Model, dto.Governance];

        string?[] expected = ["arch-md", "discovery-md", "theme-md", "design-md", "standards-md", "model-md", "governance-md"];

        Assert.Equal(expected.AsEnumerable(), documents.AsEnumerable());
        Assert.Equal("https://dev.azure.com/org/shop/_git/shop", dto.RemoteRepoUrl);
    }

    [Fact]
    public void UrlsLoseTheirCredentials()
    {
        Assert.Equal("https://dev.azure.com/org/_workitems/1", _mapper.Map(_graph.WorkItem).ExternalUrl);
        Assert.Equal("https://github.com/o/r/pull/7", _mapper.Map(_graph.Feature).PullRequestUrl);
    }

    [Fact]
    public void DocumentHashIsSha256OfUtf8Bytes()
    {
        var dto = _mapper.Map(_graph.Doc);
        var expected = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(_graph.Doc.Contents)));

        Assert.Equal(expected, dto.ContentHash);
        Assert.Equal("WorkItemDossier", dto.Type);
        Assert.Equal("dossier.md", dto.FileName);
        Assert.Equal(_graph.Doc.Contents, dto.Contents);
    }

    [Theory]
    [InlineData("agent", "Agent")]
    [InlineData("review", "ReviewAgent")]
    [InlineData("manager", "Manager")]
    [InlineData("operator", "Operator")]
    public void AuthorTypeFollowsTheAuthor(string author, string expected)
    {
        var log = _graph.Log;
        log.AgentId = author == "agent" ? Guid.NewGuid() : null;
        log.ReviewAgentId = author == "review" ? Guid.NewGuid() : null;
        log.Origin = author == "manager" ? LogAuthor.ManagerOrigin : null;

        var dto = _mapper.Map(log);

        Assert.Equal(expected, dto.AuthorType);
        Assert.Equal("", dto.AuthorName);
    }

    [Fact]
    public void ErrorsAreRedacted()
    {
        var repo = _mapper.Map(_graph.Repo);
        var workItem = _mapper.Map(_graph.WorkItem);

        Assert.Equal("git reset failed in <home>/copies/shop-1 for https://***@github.com/o/r.git", repo.CleanupError);
        Assert.Equal("Init failed reading <data-folder>/runs/1.log", workItem.LastError);
    }

    [Fact]
    public void TimestampsAreUtcWithZ()
    {
        var feature = _mapper.Map(_graph.Feature);
        var workItem = _mapper.Map(_graph.WorkItem);
        var log = _mapper.Map(_graph.Log);
        var repo = _mapper.Map(_graph.Repo);

        string?[] stamps =
        [
            feature.StartDate, feature.CompleteDate, feature.StatusChangedAt, workItem.DateCreated, workItem.DateCompleted, workItem.LastErrorAt,
            workItem.LastErrorDismissedAt, log.LogDate, repo.CleanupAt,
        ];
        Assert.All(stamps, s => Assert.Equal("2026-12-01T09:48:04.000000Z", s));
    }

    [Fact]
    public void LocalTimesAreConvertedToUtc()
    {
        var local = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Local);

        Assert.Equal(local.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'"), ManagerSyncMapper.Timestamp(local));
    }

    [Fact]
    public void IdsAreLowercase()
    {
        var link = _mapper.Map(_graph.Link);

        Assert.Equal(_graph.WorkItem.Id.ToString("D").ToLowerInvariant(), link.WorkItemSourceId);
        Assert.Equal(link.ProjectSourceId.ToLowerInvariant(), link.ProjectSourceId);
    }

    [Fact]
    public void HashIgnoresExcludedFieldsOnly()
    {
        var first = ManagerSyncCanonicalJson.Hash(_mapper.Map(_graph.WorkItem));
        _graph.WorkItem.Dossier = "changed";
        var second = ManagerSyncCanonicalJson.Hash(_mapper.Map(_graph.WorkItem));
        _graph.WorkItem.Name = "Renamed";
        var third = ManagerSyncCanonicalJson.Hash(_mapper.Map(_graph.WorkItem));

        Assert.Equal(first, second);
        Assert.NotEqual(first, third);
        Assert.Matches("^[0-9a-f]{64}$", first);
    }

    private string AllJson() => string.Join(
        "\n",
        ManagerSyncCanonicalJson.Serialize(_mapper.Map(_graph.Project)),
        ManagerSyncCanonicalJson.Serialize(_mapper.Map(_graph.RepoGroup)),
        ManagerSyncCanonicalJson.Serialize(_mapper.Map(_graph.Repo)),
        ManagerSyncCanonicalJson.Serialize(_mapper.Map(_graph.WorkItem)),
        ManagerSyncCanonicalJson.Serialize(_mapper.Map(_graph.Link)),
        ManagerSyncCanonicalJson.Serialize(_mapper.Map(_graph.Feature)),
        ManagerSyncCanonicalJson.Serialize(_mapper.Map(_graph.Doc)),
        ManagerSyncCanonicalJson.Serialize(_mapper.Map(_graph.Log)));
}
