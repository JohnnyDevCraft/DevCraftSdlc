using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Announce;

/// <summary>
/// Builds the one sentence of an utterance (WI-140 R6): who (the Work Item, once), what happened to each Feature (once
/// each), what the agent found (once), and what happens next from the scheduler's own rules. It never says a run "has
/// started" (R4.5) and never calls Approval a gate (R4.4). Pure: no I/O, no clock.
/// </summary>
public static class AnnouncementComposer
{
    public const int MaxLength = 450;

    public const int MaxFeatureSentences = 3;

    public static string Compose(AnnouncementInput input)
    {
        var utterance = new Utterance(input.Events.Select(e => e.AgentText).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)));
        FeatureSentences(input, utterance);
        RunSentences(input, utterance);
        WorkItemSentences(input, utterance);
        if (utterance.Outcomes == 0)
        {
            return "";
        }

        var identification = $"Work item {input.WorkItemNumber}, {AnnounceText.ShortName(input.WorkItemName)}:";
        return AnnounceText.Cap(identification + " " + utterance.Text, MaxLength);
    }

    /// <summary>The sentences of one utterance; the agent's text follows the first outcome, once (Analysis A11).</summary>
    private sealed class Utterance(string? agentText)
    {
        private readonly List<string> _parts = [];
        private bool _textSpoken;

        public int Outcomes { get; private set; }

        public string Text => string.Join(" ", _parts);

        public void Outcome(string sentence)
        {
            if (sentence.Length == 0)
            {
                return;
            }

            _parts.Add(sentence);
            Outcomes++;
            if (!_textSpoken && agentText is not null)
            {
                _parts.Add(Sentence(agentText));
                _textSpoken = true;
            }
        }

        public void Then(string sentence)
        {
            if (sentence.Length > 0)
            {
                _parts.Add(sentence);
            }
        }
    }

    /// <summary>The bulk tracker summary (Analysis A13).</summary>
    public static string ComposeBulk(int count, AnnounceOrigin origin) => origin == AnnounceOrigin.Tracker
        ? $"DevCraft imported {count} new work items from Trello."
        : $"DevCraft added {count} new work items.";

    private static void FeatureSentences(AnnouncementInput input, Utterance utterance)
    {
        var byFeature = input.Events.Where(e => e.FeatureId is not null).GroupBy(e => e.FeatureId!.Value).ToList();
        var created = byFeature.Where(g => g.Any(e => e.Fact == AnnouncementFact.StatusChange && e.FeatureFrom is null)).ToList();
        if (created.Count > 0)
        {
            utterance.Outcome(created.Count == 1 ? "It has a new feature." : $"It has {created.Count} new features.");
            utterance.Then(NextAction(input.Features.GetValueOrDefault(created[0].Key)?.Next, input.SlotsFull));
        }

        var others = byFeature.Except(created).ToList();
        foreach (var group in others.Take(MaxFeatureSentences))
        {
            FeatureSentence(group.ToList(), input.Features.GetValueOrDefault(group.Key), input, utterance);
        }

        if (others.Count > MaxFeatureSentences)
        {
            utterance.Then($"And {others.Count - MaxFeatureSentences} more features changed.");
        }
    }

    private static void FeatureSentence(List<AnnouncementEvent> events, AnnouncementFeature? feature, AnnouncementInput input, Utterance utterance)
    {
        var next = feature?.Next;
        var about = input.NameFeatures && feature is not null ? $" for {feature.Name}" : "";
        var change = events.LastOrDefault(e => e.Fact == AnnouncementFact.StatusChange);
        if (change is { FeatureTo: { } to })
        {
            var from = events.First(e => e.Fact == AnnouncementFact.StatusChange).FeatureFrom;
            utterance.Outcome(StatusOutcome(from, to, change.Origin, about, feature));
            utterance.Then(Closing(to, next, input.SlotsFull));
        }
        else if (events.Any(e => e.Fact == AnnouncementFact.ResolverEscalated))
        {
            utterance.Outcome($"Automatic resolution stopped{about}.");
            utterance.Then(DecisionNeeded);
        }
        else if (events.Any(e => e.Fact == AnnouncementFact.MergeNeedsPerson))
        {
            utterance.Outcome($"The merge{about} needs a person.");
        }
        else if (events.FirstOrDefault(e => e.Fact == AnnouncementFact.ReportAccepted) is { } report)
        {
            ReportOutcome(report, about, next, input.SlotsFull, utterance);
        }
    }

    /// <summary>Work Item runs (init, import) that report without a Feature (R6.4, Analysis A10).</summary>
    private static void RunSentences(AnnouncementInput input, Utterance utterance)
    {
        foreach (var report in input.Events.Where(e => e.Fact == AnnouncementFact.ReportAccepted && e.FeatureId is null))
        {
            if (report.RunOutcome == AgentRunOutcome.Failed)
            {
                utterance.Outcome($"{KindName(report.RunKind)} failed. Check the Work Item error.");
            }
            else if (report.RunKind == AgentRunKind.Import)
            {
                utterance.Outcome("The import is complete.");
            }
            else if (!input.Events.Any(e => e.IsWorkItemChange))
            {
                utterance.Outcome("Work item init is complete.");
            }
        }
    }

    private const string DecisionNeeded = "It needs your decision. Review the questions in the Feature log.";

    private static string StatusOutcome(FeatureStatus? from, FeatureStatus to, AnnounceOrigin origin, string about, AnnouncementFeature? feature)
    {
        if (to == FeatureStatus.Blocked)
        {
            var stage = from is { } blockedFrom && blockedFrom != FeatureStatus.Blocked ? blockedFrom.ToString() : "The feature";
            var pr = feature?.Next.BlockedByPullRequest == true ? " DevCraft could not create the pull request." : "";
            return $"{stage} is blocked{about}.{pr}";
        }

        if (from == FeatureStatus.Blocked)
        {
            return $"The feature is unblocked{about} and back in {to}.";
        }

        var named = about.Length > 0 ? " " + feature!.Name : "";
        return to switch
        {
            FeatureStatus.Complete => $"The feature{named} is complete.",
            FeatureStatus.Canceled => $"The feature{named} was canceled.",
            _ when origin == AnnounceOrigin.Manager => $"DevCraft Manager moved the feature{about} to {to}.",
            _ when origin == AnnounceOrigin.Operator => $"The feature was moved{about} to {to}.",
            FeatureStatus.Approval => $"The pull request is ready for review and approval{about}.",
            _ when from is { } previous && FeatureLifecycle.NextAfter(previous) == to => $"{previous} is complete{about}.",
            _ => $"The feature moved{about} to {to}.",
        };
    }

    /// <summary>What happens after the change: the evaluator's action for the new state.</summary>
    private static string Closing(FeatureStatus to, NextActionResult? next, bool slotsFull)
    {
        if (next is null)
        {
            return "";
        }

        if (to == FeatureStatus.Approval)
        {
            var reviewers = next.ReviewAgents ?? [];
            return reviewers.Count == 0 ? "" : $"Review agents {Join(reviewers)} will review it.";
        }

        return NextAction(next, slotsFull);
    }

    private static void ReportOutcome(AnnouncementEvent report, string about, NextActionResult? next, bool slotsFull, Utterance utterance)
    {
        if (report.RunOutcome == AgentRunOutcome.Failed)
        {
            utterance.Outcome($"{KindName(report.RunKind)} failed{about}. Check the Work Item error.");
            return;
        }

        switch (report.RunKind)
        {
            case AgentRunKind.Review:
                utterance.Outcome($"A review is complete{about}.");
                break;
            case AgentRunKind.BuildTest:
                // DevCraft decides the result after the run ended, so nothing here says it passed.
                utterance.Outcome($"Build and test has ended{about}.");
                break;
            case AgentRunKind.Blocked:
                utterance.Outcome($"The resolver agent could not unblock it{about}.");
                utterance.Then(DecisionNeeded);
                break;
            case AgentRunKind.StepAgent when report.RunStatus == FeatureStatus.Implementation:
                utterance.Outcome($"Implementation is complete{about}.");
                utterance.Then("DevCraft is preparing the pull request.");
                break;
            case AgentRunKind.StepAgent:
                utterance.Outcome($"{report.RunStatus} reported{about}.");
                utterance.Then(NextAction(next, slotsFull));
                break;
        }
    }

    private static string KindName(AgentRunKind? kind) => kind switch
    {
        AgentRunKind.WorkInit => "Work item init",
        AgentRunKind.Import => "Import",
        AgentRunKind.Review => "Review",
        AgentRunKind.BuildTest => "Build and test",
        AgentRunKind.Blocked => "The resolver",
        _ => "The run",
    };

    /// <summary>The next action in words (R4.4, R4.5, R6.3, A12). Never "has started".</summary>
    public static string NextAction(NextActionResult? next, bool slotsFull)
    {
        if (next is null)
        {
            return "";
        }

        var stage = next.Stage?.ToString() ?? "the next step";
        return next.Kind switch
        {
            NextActionKind.WillStart => slotsFull
                ? $"{stage} will start automatically when an agent slot becomes available."
                : $"{stage} will begin automatically.",
            NextActionKind.AwaitingRun when next.Stage == FeatureStatus.Blocked => DecisionNeeded,
            NextActionKind.AwaitingRun when next.Gated => $"{stage} is gated. Press Run to continue.",
            NextActionKind.AwaitingRun => $"When you're ready, press Run to begin {stage}.",
            NextActionKind.NoAgent => $"No agent is configured for {stage}.",
            NextActionKind.NoCopy => $"{stage} is waiting for a working copy.",
            NextActionKind.Quarantined => $"Its working copy is quarantined, so {stage} will not start automatically. Clean the copy or press Run.",
            NextActionKind.PullRequestPending => "DevCraft is preparing the pull request.",
            NextActionKind.AwaitingApproval => "It is waiting for its reviews and a merge.",
            NextActionKind.ResolverMayStart => slotsFull
                ? "A resolver agent will try to answer it first, when an agent slot becomes available."
                : "A resolver agent will try to answer it first.",
            NextActionKind.ResolverAlreadyTried or NextActionKind.ResolverLimitReached => DecisionNeeded,
            _ => "",
        };
    }

    private static void WorkItemSentences(AnnouncementInput input, Utterance utterance)
    {
        var changes = input.Events.Where(e => e.IsWorkItemChange).ToList();
        if (changes.Count == 0)
        {
            return;
        }

        var featureSpoken = input.Events.Any(e => e.FeatureId is not null);

        var last = changes[^1];
        var first = changes[0];
        var created = first.WorkItemFrom is null;
        var to = last.WorkItemTo!.Value;
        var rollup = changes.All(e => e.Origin == AnnounceOrigin.Rollup);
        var sentence = to switch
        {
            WorkItemStatus.Complete => $"Work item {input.WorkItemNumber} is complete. {ChildrenCompleteText(input.Children)}",
            WorkItemStatus.Canceled => rollup
                ? $"Work item {input.WorkItemNumber} was canceled. All of its features were canceled."
                : $"Work item {input.WorkItemNumber} was canceled.",
            WorkItemStatus.Blocked => "The work item is blocked.",
            // A roll-up to InProgress that only mirrors a Feature change is that Feature's sentence (A8).
            WorkItemStatus.InProgress when rollup && featureSpoken => "",
            WorkItemStatus.InProgress => featureSpoken && created ? "" : "The work item is in progress.",
            WorkItemStatus.Ready => "The work item is ready for initialization.",
            WorkItemStatus.Unapproved when created => "New work item, waiting for approval.",
            WorkItemStatus.Unapproved => "The work item is back to unapproved.",
            _ => $"The work item is now {to}.",
        };

        utterance.Outcome(sentence.Trim());
    }

    private static string ChildrenCompleteText(AnnouncementChildren children) =>
        children.Canceled == 0
            ? "All of its features are complete."
            : $"All of its features are closed: {children.Complete} complete and {children.Canceled} canceled.";

    private static string Sentence(string text) => text.Trim() is var t && t.Length > 0 && t[^1] is '.' or '!' or '?' ? t : text.Trim() + ".";

    private static string Join(IReadOnlyList<string> names) => names.Count switch
    {
        1 => names[0],
        2 => $"{names[0]} and {names[1]}",
        _ => string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1],
    };
}
