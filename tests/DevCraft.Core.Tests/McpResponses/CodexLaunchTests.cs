using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.Mcp;

namespace DevCraft.Core.Tests.McpResponses;

/// <summary>Codex shows a DevCraft result whole up to the MCP cap (WI-8 TASK-606, TEST-611).</summary>
public class CodexLaunchTests
{
    private static readonly OperatorShell Shell = new("/bin/sh", windows: false);
    private static readonly McpLaunch Launch = new("/opt/devcraft-service", ["mcp"], "/data/mcp/devcraft-mcp.json");

    private static AgentSystem System(string executable) => new() { Name = executable, Executable = executable };

    [Fact]
    public void TheCodexArgumentsCarryTheVerifiedOutputLimit()
    {
        var arguments = Launch.AgentArguments(System("codex"), Shell);

        Assert.Contains($"mcp_servers.devcraft.tools.devcraft_request.output_token_limit={McpLaunch.CodexOutputTokenLimit}", arguments, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCodexTomlCarriesTheVerifiedOutputLimit()
    {
        var toml = McpLaunch.CodexToml("/opt/devcraft-service", ["mcp"]);

        Assert.Contains($"[mcp_servers.devcraft.tools.devcraft_request]\noutput_token_limit = {McpLaunch.CodexOutputTokenLimit}\n", toml, StringComparison.Ordinal);
    }

    [Fact]
    public void TheOutputLimitCoversTheMcpCap()
    {
        // At least one token per four bytes of tool text.
        Assert.True(McpLaunch.CodexOutputTokenLimit * 4 >= DevCraftMcpServer.BodyLimit);
    }

    [Fact]
    public void TheClaudeArgumentsAreUnchanged()
    {
        Assert.Equal("--mcp-config '/data/mcp/devcraft-mcp.json'", Launch.AgentArguments(System("claude"), Shell));
    }
}
