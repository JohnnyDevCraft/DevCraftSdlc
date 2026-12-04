using DevCraft.Core.Automation;

namespace DevCraft.Cli;

/// <summary>
/// The situational awareness section of CLI prompts (TASK-084): the shared API-only guidance from the Core preamble when
/// <c>Situation.Enabled</c> is true, otherwise nothing. No file paths, no database details, no credentials.
/// </summary>
public static class SituationPromptContextBuilder
{
    public static string Build(bool situationEnabled) =>
        situationEnabled ? DevCraftAgentPreamble.SituationalAwareness() : string.Empty;
}
