using DevCraft.Core.Domain;

namespace DevCraft.Core.Automation;

/// <summary>
/// Whether a Feature run is attended (Spec R1.4, R1.6; WI-4 R3.1, R3.2). Every run opens an interactive terminal; this
/// table decides only the timeout rule (attended runs have none) and what the agent is told about who is watching.
/// None: always attended, including a Blocked run the operator asked for. Gated: attended only when the operator pressed
/// Run on a gated step. Full: never attended. When a run starts is still decided by the level, elsewhere.
/// </summary>
public static class LaunchModes
{
    public static bool Attended(AutomationLevel level, bool agentGated, bool runRequested) => level switch
    {
        AutomationLevel.None => true,
        AutomationLevel.Gated => agentGated && runRequested,
        _ => false,
    };
}
