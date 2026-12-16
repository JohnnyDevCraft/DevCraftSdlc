using DevCraft.Core.Git;

namespace DevCraft.Core.Tests.Git;

/// <summary>The pure refresh rules for a Project's stored remote (WI-151 R3, D1, TEST-010 to TEST-015).</summary>
public sealed class RemoteRefreshDecisionTests
{
    private readonly RemoteRefreshDecision _decision = new();

    private static IReadOnlyList<ProjectRemote> NoOthers => [];

    [Fact]
    public void BlankIsFilledFromSingleOrigin()
    {
        var outcome = _decision.Decide("", [OriginResult.Found("https://u:p@github.com/a/b.git")], NoOthers);

        Assert.Equal(RemoteRefreshOutcomeKind.Fill, outcome.Kind);
        Assert.Equal("https://github.com/a/b.git", outcome.StoredValue);
        Assert.True(outcome.Changes);
        Assert.DoesNotContain("u:p", outcome.Describe(), StringComparison.Ordinal);
    }

    [Fact]
    public void SameRepositoryIsUnchanged()
    {
        var same = _decision.Decide("git@github.com:a/b.git", [OriginResult.Found("https://github.com/a/b")], NoOthers);
        var withCredentials = _decision.Decide("https://tok@github.com/a/b.git", [OriginResult.Found("git@github.com:a/b.git")], NoOthers);

        Assert.Equal(RemoteRefreshOutcomeKind.NoChange, same.Kind);
        Assert.Equal("git@github.com:a/b.git", same.StoredValue);
        Assert.False(same.Changes);
        Assert.Equal(RemoteRefreshOutcomeKind.StripCredentials, withCredentials.Kind);
        Assert.Equal("https://github.com/a/b.git", withCredentials.StoredValue);
        Assert.DoesNotContain("tok", withCredentials.Describe(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://github.com/a/c.git")]
    [InlineData("https://github.com/z/b.git")]
    public void DifferentOrRenamedRepositoryIsConflict(string found)
    {
        var outcome = _decision.Decide("https://github.com/a/b", [OriginResult.Found(found)], NoOthers);

        Assert.Equal(RemoteRefreshOutcomeKind.Conflict, outcome.Kind);
        Assert.Equal("https://github.com/a/b", outcome.StoredValue);
        Assert.False(outcome.Changes);
        Assert.True(outcome.Reportable);
    }

    [Fact]
    public void CopiesThatDisagreeKeepStored()
    {
        var outcome = _decision.Decide("", [OriginResult.Found("https://x:y@github.com/a/b.git"), OriginResult.Found("https://github.com/a/other.git")], NoOthers);

        Assert.Equal(RemoteRefreshOutcomeKind.CopiesDisagree, outcome.Kind);
        Assert.Equal("", outcome.StoredValue);
        Assert.Contains("github.com/a/b", outcome.Describe(), StringComparison.Ordinal);
        Assert.Contains("github.com/a/other", outcome.Describe(), StringComparison.Ordinal);
        Assert.DoesNotContain("x:y", outcome.Describe(), StringComparison.Ordinal);
    }

    [Fact]
    public void CopiesOfOneRepositoryInDifferentFormsAgree()
    {
        var outcome = _decision.Decide("", [OriginResult.Found("git@github.com:a/b.git"), OriginResult.Found("https://github.com/a/b")], NoOthers);

        Assert.Equal(RemoteRefreshOutcomeKind.Fill, outcome.Kind);
    }

    [Theory]
    [InlineData("")]
    [InlineData("https://github.com/a/b")]
    public void NoOriginAndUnavailableKeepStored(string stored)
    {
        var outcome = _decision.Decide(stored, [OriginResult.NoOrigin, OriginResult.Unavailable("gone")], NoOthers);

        Assert.Equal(RemoteRefreshOutcomeKind.Keep, outcome.Kind);
        Assert.Equal(stored, outcome.StoredValue);
        Assert.False(outcome.Reportable);
        Assert.Equal(RemoteRefreshOutcomeKind.Keep, _decision.Decide(stored, [], NoOthers).Kind);
    }

    [Fact]
    public void DuplicateOfAnotherProjectIsReportedNotMerged()
    {
        var outcome = _decision.Decide("", [OriginResult.Found("https://github.com/a/b.git")], [new ProjectRemote("Other", "git@github.com:a/b.git")]);

        Assert.Equal(RemoteRefreshOutcomeKind.Fill, outcome.Kind);
        Assert.Equal("Other", outcome.DuplicateOf);
        Assert.Contains("Other", outcome.Describe(), StringComparison.Ordinal);
    }

    /// <summary>
    /// Security review L1: an origin that is not a URL or the scp form (for example one that starts with "-", or ext::) is
    /// never stored, even into a blank remote; the stored value is kept and the outcome is reported for the operator.
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData("https://github.com/a/b.git")]
    public void OriginThatIsNotARepositoryAddressIsKeptAndReported(string stored)
    {
        var outcome = _decision.Decide(stored, [OriginResult.Found("--upload-pack=touch /tmp/x")], NoOthers);
        var mixed = _decision.Decide(stored, [OriginResult.Found("https://github.com/a/b.git"), OriginResult.Found("ext::sh -c x")], NoOthers);

        Assert.Equal(RemoteRefreshOutcomeKind.UnsafeOrigin, outcome.Kind);
        Assert.Equal(stored, outcome.StoredValue);
        Assert.False(outcome.Changes);
        Assert.True(outcome.Reportable);
        Assert.True(outcome.IsConflict);
        Assert.Equal(RemoteRefreshOutcomeKind.UnsafeOrigin, mixed.Kind);
        Assert.Equal(stored, mixed.StoredValue);
    }
}
