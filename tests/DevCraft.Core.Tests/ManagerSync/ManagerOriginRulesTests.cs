using DevCraft.Core.ManagerSync;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>
/// TEST-051 (shared rule, reused by the Phase 7 discovery validator): a Manager origin is an absolute HTTPS URL without a
/// trailing slash, up to 512 characters (R2). Plain HTTP is accepted only for 127.0.0.1 and localhost, and only when the
/// loopback test switch is on.
/// </summary>
public class ManagerOriginRulesTests
{
    [Theory]
    [InlineData("https://manager.example.com", "https://manager.example.com")]
    [InlineData("https://manager.example.com/", "https://manager.example.com")]
    [InlineData("  https://Manager.Example.com//  ", "https://manager.example.com")]
    [InlineData("https://manager.example.com:8443/devcraft/", "https://manager.example.com:8443/devcraft")]
    public void Normalize_AcceptsHttpsAndStripsTrailingSlash(string input, string expected)
    {
        var result = ManagerOriginRules.Normalize(input, ManagerLoopbackHttp.Refused);

        Assert.Null(result.Error);
        Assert.Equal(expected, result.Origin);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("manager.example.com")]
    [InlineData("/relative/path")]
    [InlineData("http://manager.example.com")]
    [InlineData("ftp://manager.example.com")]
    [InlineData("https://user:pass@manager.example.com")]
    [InlineData("https://manager.example.com/?a=1")]
    [InlineData("https://manager.example.com/#x")]
    public void Normalize_RejectsAnythingButAbsoluteHttps(string input)
    {
        var result = ManagerOriginRules.Normalize(input, ManagerLoopbackHttp.Refused);

        Assert.Null(result.Origin);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }

    [Fact]
    public void Normalize_RejectsOriginsLongerThan512()
    {
        var atLimit = "https://m.example.com/" + new string('a', 512 - "https://m.example.com/".Length);
        var overLimit = atLimit + "a";

        Assert.Equal(atLimit, ManagerOriginRules.Normalize(atLimit, ManagerLoopbackHttp.Refused).Origin);
        Assert.NotNull(ManagerOriginRules.Normalize(overLimit, ManagerLoopbackHttp.Refused).Error);
    }

    [Theory]
    [InlineData("http://127.0.0.1:8123", "http://127.0.0.1:8123")]
    [InlineData("http://localhost:8123/", "http://localhost:8123")]
    public void Normalize_LoopbackHttp_OnlyWhenAllowed(string input, string expected)
    {
        Assert.NotNull(ManagerOriginRules.Normalize(input, ManagerLoopbackHttp.Refused).Error);
        Assert.Equal(expected, ManagerOriginRules.Normalize(input, ManagerLoopbackHttp.Allowed).Origin);
    }

    [Theory]
    [InlineData("http://manager.example.com:8123")]
    [InlineData("http://192.168.1.10:8123")]
    [InlineData("http://127.0.0.2:8123")]
    [InlineData("http://localhost.example.com:8123")]
    public void Normalize_LoopbackSwitch_NeverAppliesToOtherHosts(string input)
    {
        Assert.NotNull(ManagerOriginRules.Normalize(input, ManagerLoopbackHttp.Allowed).Error);
    }

    [Fact]
    public void LoopbackFromEnvironment_IsOffUnlessTheVariableIsOne()
    {
        var before = Environment.GetEnvironmentVariable(ManagerOriginRules.AllowLoopbackHttpVariable);
        try
        {
            Environment.SetEnvironmentVariable(ManagerOriginRules.AllowLoopbackHttpVariable, null);
            Assert.Equal(ManagerLoopbackHttp.Refused, ManagerOriginRules.LoopbackHttpFromEnvironment());
            Assert.NotNull(ManagerOriginRules.Normalize("http://127.0.0.1:8123").Error);

            Environment.SetEnvironmentVariable(ManagerOriginRules.AllowLoopbackHttpVariable, "true");
            Assert.Equal(ManagerLoopbackHttp.Refused, ManagerOriginRules.LoopbackHttpFromEnvironment());

            Environment.SetEnvironmentVariable(ManagerOriginRules.AllowLoopbackHttpVariable, "1");
            Assert.Equal(ManagerLoopbackHttp.Allowed, ManagerOriginRules.LoopbackHttpFromEnvironment());
            Assert.Equal("http://127.0.0.1:8123", ManagerOriginRules.Normalize("http://127.0.0.1:8123").Origin);
        }
        finally
        {
            Environment.SetEnvironmentVariable(ManagerOriginRules.AllowLoopbackHttpVariable, before);
        }
    }
}
