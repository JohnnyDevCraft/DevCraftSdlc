using DevCraft.Core.Domain;

namespace DevCraft.Core.Automation;

/// <summary>
/// Whether a Feature run opens an interactive terminal (WI-4 R3.1, R3.2). None: always, including a Blocked run the
/// operator asked for. Gated: only when the operator pressed Run on a gated step. Full: never, including Blocked runs.
/// The run kind (step or Blocked) does not change the answer.
/// </summary>
public static class LaunchModes
{
    public static bool Interactive(AutomationLevel level, bool agentGated, bool runRequested) => level switch
    {
        AutomationLevel.None => true,
        AutomationLevel.Gated => agentGated && runRequested,
        _ => false,
    };
}
