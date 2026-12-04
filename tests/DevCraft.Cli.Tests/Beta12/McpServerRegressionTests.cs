using DevCraft.Core.Mcp;

namespace DevCraft.Cli.Tests.Beta12;

public sealed class McpServerRegressionTests
{
    [Fact]
    public async Task StdoutCarriesOnlyProtocol()
    {
        var options = new McpServerOptions("http://127.0.0.1:1", Path.Combine(Path.GetTempPath(), "missing-token"), Path.GetTempPath());
        var input = new StringReader(
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{}}\n" +
            "{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}\n" +
            "{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/list\"}\n");
        var output = new StringWriter();

        await new DevCraftMcpServer(options).RunAsync(input, output);

        var lines = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);
        Assert.All(lines, line => Assert.Equal("2.0", System.Text.Json.Nodes.JsonNode.Parse(line)!["jsonrpc"]!.GetValue<string>()));
    }
}
