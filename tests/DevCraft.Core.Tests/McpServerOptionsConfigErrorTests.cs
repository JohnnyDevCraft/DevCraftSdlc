using System.Text.Json;
using DevCraft.Core.Configuration;
using DevCraft.Core.Mcp;

namespace DevCraft.Core.Tests;

/// <summary>S16: an unreadable AppConfig.json still gives defaults, but says why instead of hiding it.</summary>
public class McpServerOptionsConfigErrorTests
{
    [Fact]
    public void MalformedConfigReportsError()
    {
        var options = McpServerOptions.From([], () => throw new JsonException("'}' is invalid after a value. LineNumber: 3"));

        Assert.NotNull(options.ConfigError);
        Assert.Contains("LineNumber: 3", options.ConfigError, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadableConfigHasNoError()
    {
        var options = McpServerOptions.From([], () => new AppConfig());

        Assert.Null(options.ConfigError);
    }
}
