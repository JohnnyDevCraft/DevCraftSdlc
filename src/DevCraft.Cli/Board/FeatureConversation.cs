using System.Text.Json;
using System.Text.Json.Nodes;
using DevCraft.Cli.Agents;
using DevCraft.Cli.Menus;
using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Configuration;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Board;

/// <summary>
/// "Start a conversation about the feature" (Beta 12 TASK-028): an interactive agent in this terminal, in the Feature's
/// working copy (else the current folder), with the prompt built from <c>GET /api/features/{id}/context</c>.
/// </summary>
public sealed class FeatureConversation(CliSession session, FeatureTools tools)
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static string Prompt(FeatureCard card, JsonObject context) =>
        $"""
        You are helping the operator with the DevCraft Feature "{card.Name}" ({card.Status}) of project {card.Project.Name},
        Work Item {card.WorkItem.TitleId} {card.WorkItem.Name}.

        Start by summarizing where the Feature stands, then ask the operator what they want to work on. DevCraft keeps the
        Feature's documents and log in its database: change them through the DevCraft API or the CLI, not by editing files
        in a .devcraft folder.

        The Feature context from DevCraft (feature, work item, project, documents, log, standards, architectures,
        governance, skills and the other features of the work item):

        ```json
        {context.ToJsonString(Indented)}
        ```
        """;

    public void Start(FeatureCard card)
    {
        ApiResult<JsonObject> context = session.Call(ct => session.Client.GetFeatureContextAsync(card.Id, ct));
        if (!context.IsSuccess || context.Value is null)
        {
            session.Report(context);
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

        string directory = !string.IsNullOrWhiteSpace(card.WorkingCopy) && Directory.Exists(card.WorkingCopy)
            ? card.WorkingCopy
            : session.LaunchDirectory;
        int exitCode = new InteractiveAgentLauncher(tools.Interactive, tools.Shell, session.Console).Launch(choice, Prompt(card, context.Value), directory);
        session.Console.WriteStatus(exitCode == 0
            ? $"The conversation about {card.Name} ended."
            : $"{choice.System.Name} exited with code {exitCode}.");
    }
}
