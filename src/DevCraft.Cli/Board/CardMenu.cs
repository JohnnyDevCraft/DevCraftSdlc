using DevCraft.Cli.Assist;
using DevCraft.Cli.Menus;
using DevCraft.Core.Domain;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Automation;

namespace DevCraft.Cli.Board;

/// <summary>
/// The menu Space or Enter opens on a card (Beta 12 TASK-022, TASK-025, AN-04): Open details first, then the eligible
/// actions (Open in VS Code and Open in Terminal among them, through the service, WI-143 R5.1), then the Git working-copy
/// actions (only with a working copy, hidden while an agent runs), the feature conversation and AI Assist. One choice
/// per visit; the caller refreshes afterwards.
/// </summary>
public sealed class CardMenu(CliSession session, FeatureTools tools)
{
    public const string OpenDetails = "Open details";
    public const string StartConversation = "Start a conversation about the feature";
    public const string Back = "Back";

    /// <summary>The UI's "Recheck merge" on a local-only Feature in Approval (WI-143 R10.7).</summary>
    public const string RecheckMerge = "Recheck merge";

    public static IReadOnlyList<string> Choices(FeatureCard card, bool includeDetails)
    {
        List<string> choices = [];
        if (includeDetails)
        {
            choices.Add(OpenDetails);
        }

        choices.AddRange(FeatureActionEligibility.Available(card).Select(FeatureActionEligibility.Label));
        if (FeatureGitActions.Offered(card))
        {
            choices.AddRange(FeatureGitActions.All);
        }

        if (card.LocalOnly && card.Status == FeatureStatus.Approval)
        {
            choices.Add(RecheckMerge);
        }

        choices.Add(StartConversation);

        choices.Add(AssistAction.Label);
        choices.Add(Back);
        return choices;
    }

    public void Run(FeatureCard card, bool includeDetails = true)
    {
        string choice = session.Console.Select($"{card.Name} ({card.Status})", Choices(card, includeDetails));
        if (choice == Back)
        {
            return;
        }

        if (choice == OpenDetails)
        {
            new FeatureDetailScreen(session, tools).Run(card.Id);
            return;
        }

        FeatureAction? action = FeatureActionEligibility.Available(card)
            .Select(a => (FeatureAction?)a)
            .FirstOrDefault(a => FeatureActionEligibility.Label(a!.Value) == choice);
        if (action is { } eligible)
        {
            new FeatureActionRunner(session).Perform(eligible, card);
            return;
        }

        if (FeatureGitActions.All.Contains(choice))
        {
            new FeatureGitActions(session, tools).Run(choice, card);
            return;
        }

        if (choice == RecheckMerge)
        {
            new FeatureActionRunner(session).RecheckMerge(card.Id);
            return;
        }

        if (choice == StartConversation)
        {
            new FeatureConversation(session, tools).Start(card);
            return;
        }

        if (choice == AssistAction.Label)
        {
            new AssistAction(session).Run(AssistTargetType.Feature, card.Id);
        }
    }
}
