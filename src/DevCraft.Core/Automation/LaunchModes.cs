using DevCraft.Core.Domain;

namespace DevCraft.Core.Automation;

/// <summary>
/// Whether a Feature run opens an interactive terminal (WI-4 R3.1, R3.2). None: always, including a Blocked run the
/// operator asked for. Gated: only when the operator pressed Run on a gated step. Full: never, including Blocked runs.
/// The run kind does not change the answer; it is a parameter so the rule is stated for every kind.
/// </summary>
public static class LaunchModes
{
    public static bool Interactive(AutomationLevel level, bool agentGated, bool runRequested, AgentRunKind kind) => level switch
    {
        AutomationLevel.None => true,
        AutomationLevel.Gated => agentGated && runRequested,
        _ => false,
    };
}
