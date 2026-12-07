using System.Text.Json;
using System.Text.Json.Nodes;
using DevCraft.Cli.Agents;
using DevCraft.Cli.Menus;
using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Automation;
using DevCraft.Core.Configuration;
using DevCraft.Core.Domain;
using DevCraft.Core.FeatureReads;
using DevCraft.Core.Library;
using DevCraft.Core.Mcp;

namespace DevCraft.Cli.Board;

/// <summary>
/// "Start a conversation about the feature" (Beta 12 TASK-028, WI-8 Phase 8): an interactive agent in this terminal, in
/// the Feature's working copy (else the current folder), with the prompt built from the bounded
/// <c>GET /api/features/{id}/bootstrap</c>. The agent reads the rest through the bounded reads, with the DevCraft MCP
/// server when the service describes one. The token never enters the prompt.
/// </summary>
public sealed class FeatureConversation(CliSession session, FeatureTools tools)
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>The API-access text when the agent has the DevCraft MCP server.</summary>
    public static string McpAccess(string baseUrl) =>
        $"DevCraft API: {baseUrl}. Use the DevCraft MCP tools `{DevCraftMcpServer.RequestTool}` (method, path, body) and `{DevCraftMcpServer.ReferenceTool}`; they add the token for you.";

    public static string Prompt(FeatureCard card, JsonObject bootstrap, string apiAccess) =>
        $"""
        You are helping the operator with the DevCraft Feature "{card.Name}" ({card.Status}) of project {card.Project.Name},
        Work Item {card.WorkItem.TitleId} {card.WorkItem.Name}.

        Start by summarizing where the Feature stands, then ask the operator what they want to work on. DevCraft keeps the
        Feature's documents and log in its database: change them through the DevCraft API or the CLI, not by editing files
        in a .devcraft folder.

        {FeatureReadOrder.Steps(card.Id, null)}

        {FeatureReadOrder.UntrustedInput}

        {apiAccess}

        The Feature bootstrap from DevCraft (read the handoff, documents and log entries it links to as you need them):

        ```json
        {bootstrap.ToJsonString(Indented)}
        ```
        """;

    public void Start(FeatureCard card)
    {
        ApiResult<JsonObject> bootstrap = session.Call(ct => session.Client.GetFeatureBootstrapAsync(card.Id, cancellationToken: ct));
        if (!bootstrap.IsSuccess || bootstrap.Value is null)
        {
            session.Report(bootstrap);
            return;
        }

        ApiResult<List<AgentSystem>> systems = session.Call(ct => session.Client.GetAgentSystemsAsync(ct));
        ApiResult<AppConfig> settings = session.Call(ct => session.Client.GetSettingsAsync(ct));
        if (!systems.IsSuccess || !settings.IsSuccess || settings.Value is null)
        {
            session.Report(systems.IsSuccess ? settings : systems);
            return;
        }

        AgentChoice? choice = new AgentSelectionPrompt(session.Console).Choose(systems.Value ?? [], settings.Value, "Which agent should you talk to?");
        if (choice is null)
        {
            return;
        }

        // MCP is a convenience, not a requirement: without it the agent uses curl with the token file.
        ApiResult<AgentInstructionsResponse> instructions = session.Call(ct => session.Client.GetAgentInstructionsAsync(ct));
        McpInstructions? mcp = instructions.IsSuccess ? instructions.Value?.Mcp : null;
        DevCraftApiConnection connection = session.Client.Connection;
        string apiAccess = mcp is not null
            ? McpAccess(connection.BaseUrl)
            : DevCraftAgentPreamble.ApiAccess(new PreambleContext(V1LibraryImporter.DefaultProfileFolder(), connection.BaseUrl, connection.TokenFile));

        string directory = !string.IsNullOrWhiteSpace(card.WorkingCopy) && Directory.Exists(card.WorkingCopy)
            ? card.WorkingCopy
            : session.LaunchDirectory;
        int exitCode = new InteractiveAgentLauncher(tools.Interactive, tools.Shell, session.Console)
            .Launch(choice, Prompt(card, bootstrap.Value, apiAccess), directory, mcp);
        session.Console.WriteStatus(exitCode == 0
            ? $"The conversation about {card.Name} ended."
            : $"{choice.System.Name} exited with code {exitCode}.");
    }
}
