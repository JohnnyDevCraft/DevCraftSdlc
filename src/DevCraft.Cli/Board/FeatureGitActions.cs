using System.Text.Json;
using DevCraft.Cli.Agents;
using DevCraft.Cli.Menus;
using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Configuration;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Board;

/// <summary>
/// The kept Git working-copy actions on a card (Beta 12 TASK-027, C2): they run in the Feature's working copy only (never
/// the launch folder, which may be another Feature's busy copy), read the branch template, variables and feature types from <c>GET /api/settings</c>, write
/// the commit message with the built-in agent through <see cref="HeadlessAgentRunner"/>, and are not offered while
/// the card shows a running agent
/// or the Feature has no working copy.
/// </summary>
public sealed class FeatureGitActions(CliSession session, FeatureTools tools)
{
    public const string CommitCode = "Commit Code";
    public const string SwitchAndPull = "Switch and Pull";
    public const string CreateBranch = "Create Branch";
    public const string MergeFrom = "Merge From";
    public const string NoWorkingCopy = "This Feature has no working copy; Git actions are offered once it has one.";

    public static readonly IReadOnlyList<string> All = [CommitCode, SwitchAndPull, CreateBranch, MergeFrom];

    /// <summary>Only on a card with its own working copy, and hidden while an agent runs in it.</summary>
    public static bool Offered(FeatureCard card) => !card.IsActive && HasWorkingCopy(card);

    private static bool HasWorkingCopy(FeatureCard card) => !string.IsNullOrWhiteSpace(card.WorkingCopy);

    public void Run(string action, FeatureCard card)
    {
        if (!HasWorkingCopy(card))
        {
            session.Console.WriteStatus(NoWorkingCopy);
            return;
        }

        if (!Offered(card))
        {
            session.Console.WriteStatus("An agent is running in this working copy; Git actions are not offered until it finishes.");
            return;
        }

        string directory = card.WorkingCopy!;
        if (!Directory.Exists(directory))
        {
            session.Console.WriteStatus($"The working copy {directory} does not exist.");
            return;
        }

        ApiResult<AppConfig> settings = session.Call(ct => session.Client.GetSettingsAsync(ct));
        if (!settings.IsSuccess || settings.Value is null)
        {
            session.Report(settings);
            return;
        }

        WorkingCopyGitActions git = new(session.Console, tools.Git, directory, settings.Value.Git, settings.Value.FeatureTypes,
            prompt => WriteCommitMessage(settings.Value, prompt, directory));
        string? notice;
        try
        {
            notice = action switch
            {
                CommitCode => git.CommitCode(),
                SwitchAndPull => git.SwitchAndPull(),
                CreateBranch => git.CreateBranch(new BranchContext(card.Branch, card.WorkItem.TitleId, card.WorkItem.Name)),
                MergeFrom => git.MergeFrom(),
                _ => null,
            };
        }
        catch (InvalidOperationException exception)
        {
            // ProcessGitRunner throws this when git is missing or will not start; report it and stay on the Board.
            notice = exception.Message;
        }

        if (!string.IsNullOrWhiteSpace(notice))
        {
            session.Console.WriteStatus(notice);
        }
    }

    private CommitMessageResponse WriteCommitMessage(AppConfig settings, string prompt, string directory)
    {
        ApiResult<List<AgentSystem>> systems = session.Call(ct => session.Client.GetAgentSystemsAsync(ct));
        if (!systems.IsSuccess)
        {
            return new CommitMessageResponse(false, systems.Message ?? "Could not read the agent systems.", "");
        }

        if (AgentChoice.BuiltIn(settings, systems.Value ?? []) is not { } choice)
        {
            return new CommitMessageResponse(false, "No active agent system is configured. Set one up under Agents > Agent Systems.", "");
        }

        HeadlessAgentRunner runner = new(tools.Shell, tools.Git);
        HeadlessAgentResult result = session.Console.RunStatus(
            $"Writing a commit message with {choice.System.Name}...",
            () => runner.Run(choice, prompt, directory));
        if (result.ChangedPaths.Count > 0)
        {
            session.Console.WriteStatus($"Warning: the agent changed files although it was told not to: {string.Join(", ", result.ChangedPaths)}");
        }

        return result.Ok && result.Json is JsonElement json
            ? CommitMessageResponse.Parse(json.GetRawText())
            : new CommitMessageResponse(false, result.Error ?? "The agent did not answer.", "");
    }
}
