using DevCraft.Core.Configuration;
using DevCraft.Core.Logging;
using Microsoft.Extensions.Logging;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>TEST-042: OAuth codes, tokens and verifiers never reach the service log (R15).</summary>
public class ServiceLogRedactorTests
{
    private const string Value = "def50200a1b2c3d4e5f6.secret_value-~9";

    [Theory]
    [InlineData("GET /callback?code=" + Value + "&state=abc")]
    [InlineData("grant_type=authorization_code&code=" + Value + "&redirect_uri=x")]
    [InlineData("access_token=" + Value)]
    [InlineData("grant_type=refresh_token&refresh_token=" + Value)]
    [InlineData("code_verifier=" + Value + "&client_id=1")]
    [InlineData("{\"token_type\":\"Bearer\",\"access_token\":\"" + Value + "\",\"refresh_token\":\"" + Value + "\"}")]
    [InlineData("Authorization: Bearer " + Value)]
    public void RedactsOAuthValues(string input)
    {
        var result = ServiceLogRedactor.Redact(input, []);

        Assert.DoesNotContain(Value, result);
        Assert.DoesNotContain("def50200", result);
    }

    /// <summary>
    /// The redactor skips a pattern when its key word is absent (scan budget, TEST-093); every key word is matched without
    /// regard to case, exactly as the patterns are, so mixed-case secrets are still masked.
    /// </summary>
    [Theory]
    [InlineData("GET /callback?Code=" + Value)]
    [InlineData("ID_TOKEN=" + Value)]
    [InlineData("Client_Secret=" + Value)]
    [InlineData("Code_Verifier=" + Value)]
    [InlineData("{\"Refresh_Token\" : \"" + Value + "\"}")]
    [InlineData("{\"CLIENT_SECRET\":\"" + Value + "\"}")]
    [InlineData("AUTHORIZATION = token " + Value)]
    [InlineData("curl -H 'X: BEARER " + Value + "'")]
    [InlineData("Server=db;User=sa;PassWord=" + Value + ";")]
    [InlineData("Server=db;PWD = " + Value)]
    public void RedactsWhateverTheCase(string input)
    {
        var result = ServiceLogRedactor.Redact(input, []);

        Assert.DoesNotContain(Value, result);
    }

    [Theory]
    [InlineData("Agent exited with exit_code=1")]
    [InlineData("statuscode=200 for /api/manager/status")]
    [InlineData("grant_type=refresh_token")]
    public void LeavesNamesThatOnlyLookLikeOAuthFields(string input)
    {
        Assert.Equal(input, ServiceLogRedactor.Redact(input, []));
    }

    [Fact]
    public void RedactsRuntimeRegisteredSecret()
    {
        using var directory = new TestDirectory();
        var noon = new DateTime(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc);
        var writer = new ServiceLogWriter(directory.Path, () => new LoggingSettings(), () => noon, ["apitoken0123456789"]);
        ILogSecretRegistry registry = writer;

        registry.Register("rotatedrefreshtoken0123456789abcdef");
        writer.Write(new ServiceLogEntry(Guid.NewGuid(), noon, null, LogLevel.Warning, "Manager", "refresh",
            "refresh failed for rotatedrefreshtoken0123456789abcdef", "at apitoken0123456789"));

        var text = File.ReadAllText(Path.Combine(directory.Path, "service-2026-12-05.jsonl"));
        Assert.DoesNotContain("rotatedrefreshtoken0123456789abcdef", text);
        Assert.DoesNotContain("apitoken0123456789", text);
        Assert.Contains("refresh failed for ***", text);
    }

    [Fact]
    public void KeepsOnlyTheNewestRuntimeSecrets()
    {
        // N7: every refresh registers new tokens; the list is capped so it cannot grow for the life of the service.
        using var directory = new TestDirectory();
        var noon = new DateTime(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc);
        var writer = new ServiceLogWriter(directory.Path, () => new LoggingSettings(), () => noon);
        for (var i = 0; i <= ServiceLogWriter.MaxRegisteredSecrets; i++)
        {
            writer.Register($"rotatedtoken{i:D4}abcdef0123456789");
        }

        writer.Write(new ServiceLogEntry(Guid.NewGuid(), noon, null, LogLevel.Warning, "Manager", "refresh",
            $"old rotatedtoken0000abcdef0123456789 new rotatedtoken{ServiceLogWriter.MaxRegisteredSecrets:D4}abcdef0123456789", null));

        var text = File.ReadAllText(Path.Combine(directory.Path, "service-2026-12-05.jsonl"));
        Assert.Contains("old rotatedtoken0000abcdef0123456789 new ***", text);
    }

    [Fact]
    public void ConfiguredSecretsOutliveTheRuntimeCap()
    {
        using var directory = new TestDirectory();
        var noon = new DateTime(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc);
        var writer = new ServiceLogWriter(directory.Path, () => new LoggingSettings(), () => noon, ["apitoken0123456789"]);
        for (var i = 0; i < ServiceLogWriter.MaxRegisteredSecrets * 2; i++)
        {
            writer.Register($"rotatedtoken{i:D4}abcdef0123456789");
        }

        writer.Write(new ServiceLogEntry(Guid.NewGuid(), noon, null, LogLevel.Warning, "Api", "call", "token apitoken0123456789", null));

        Assert.DoesNotContain("apitoken0123456789", File.ReadAllText(Path.Combine(directory.Path, "service-2026-12-05.jsonl")));
    }
}
