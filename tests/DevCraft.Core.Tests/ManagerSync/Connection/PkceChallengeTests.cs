using System.Text.RegularExpressions;
using DevCraft.Core.ManagerSync.Connection;

namespace DevCraft.Core.Tests.ManagerSync.Connection;

/// <summary>TEST-071 (TASK-071, R10): PKCE S256 per RFC 7636.</summary>
public partial class PkceChallengeTests
{
    [Fact]
    public void VerifierIs43Base64UrlCharacters()
    {
        var first = PkceChallenge.Create();
        var second = PkceChallenge.Create();

        Assert.Equal(43, first.Verifier.Length);
        Assert.Matches(Base64Url(), first.Verifier);
        Assert.Matches(Base64Url(), first.Challenge);
        Assert.NotEqual(first.Verifier, second.Verifier);
        Assert.Equal("S256", PkceChallenge.Method);
    }

    [Fact]
    public void ChallengeMatchesTheRfc7636TestVector()
    {
        var pkce = PkceChallenge.FromVerifier("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk");

        Assert.Equal("E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM", pkce.Challenge);
    }

    [Fact]
    public void ToStringNeverShowsTheVerifier()
    {
        var pkce = PkceChallenge.Create();

        Assert.DoesNotContain(pkce.Verifier, pkce.ToString());
    }

    [GeneratedRegex("^[A-Za-z0-9_-]+$")]
    private static partial Regex Base64Url();
}
