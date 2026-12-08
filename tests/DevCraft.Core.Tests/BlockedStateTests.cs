using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Tests;

/// <summary>WI-133 R5.5, R5.7: one rule for why a blocked Feature is not moving and whether Run is accepted.</summary>
public class BlockedStateTests
{
    private static BlockedFacts Facts(
        bool running = false,
        bool agent = true,
        bool gated = false,
        AutomationLevel automation = AutomationLevel.Full,
        bool requested = false,
        bool copy = true,
        bool quarantined = false,
        bool limit = false,
        bool tried = false) =>
        new(running, agent, gated, automation, requested, copy, quarantined, limit, tried);

    public static TheoryData<string, BlockedReason> Cases() => new()
    {
        { "none", BlockedReason.WaitingForRun },
        { "gated", BlockedReason.WaitingForRun },
        { "full", BlockedReason.RunQueued },
        { "requested", BlockedReason.RunQueued },
        { "no-agent", BlockedReason.NoBlockedAgent },
        { "limit", BlockedReason.LimitReached },
        { "quarantined", BlockedReason.Quarantined },
        { "running", BlockedReason.ResolverRunning },
        { "tried", BlockedReason.AwaitingOperator },
        { "no-copy", BlockedReason.AwaitingOperator },
        { "none-limit", BlockedReason.WaitingForRun },
        { "none-limit-tried", BlockedReason.AwaitingOperator },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void Reason_FollowsTheSchedulerRules(string scenario, BlockedReason expected)
    {
        var facts = scenario switch
        {
            "none" => Facts(automation: AutomationLevel.None),
            "gated" => Facts(automation: AutomationLevel.Gated, gated: true),
            "full" => Facts(),
            "requested" => Facts(automation: AutomationLevel.None, requested: true, tried: true),
            "no-agent" => Facts(agent: false),
            "limit" => Facts(limit: true, tried: true),
            "quarantined" => Facts(quarantined: true),
            "running" => Facts(running: true, limit: true),
            "tried" => Facts(tried: true),
            // PR #11 review nit 2: at level None the limit does not bind (R5.5, A14), so it is never the reason shown.
            "none-limit" => Facts(automation: AutomationLevel.None, limit: true),
            "none-limit-tried" => Facts(automation: AutomationLevel.None, limit: true, tried: true),
            _ => Facts(copy: false),
        };

        Assert.Equal(expected, BlockedState.Reason(facts));
    }

    [Theory]
    [InlineData("no-agent", "no Blocked agent")]
    [InlineData("quarantined", "quarantined")]
    [InlineData("no-copy", "no working copy")]
    public void RunRefusal_NamesTheReason(string scenario, string text)
    {
        var facts = scenario switch
        {
            "no-agent" => Facts(agent: false),
            "quarantined" => Facts(quarantined: true),
            _ => Facts(copy: false),
        };

        Assert.Contains(text, BlockedState.RunRefusal(facts));
    }

    [Fact]
    public void RunRefusal_TriedOrAtLimit_Accepted()
    {
        Assert.Null(BlockedState.RunRefusal(Facts(tried: true, limit: true)));
    }
}
