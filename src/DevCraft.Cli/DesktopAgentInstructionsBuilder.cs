using DevCraft.Core.Automation;
using DevCraft.Core.Configuration;

namespace DevCraft.Cli;

/// <summary>
/// The desktop agent instructions the CLI prints. The text comes from the shared Core preamble (R2.5, CL-004), the same
/// one behind <c>GET /api/agent-instructions</c>, with the API-only situational section when it is enabled (TASK-084).
/// </summary>
public static class DesktopAgentInstructionsBuilder
{
    public static string Build(string profileDirectory)
    {
        AppConfig config = ServiceAppConfigReader.Load();
        return Build(ServiceContext(profileDirectory, config), config.Situation.Enabled);
    }

    public static string Build(PreambleContext context, bool situationEnabled) =>
        DevCraftAgentPreamble.DesktopInstructions(context, SituationPromptContextBuilder.Build(situationEnabled));

    /// <summary>The installed service's API URL and token file, from its AppConfig.json.</summary>
    private static PreambleContext ServiceContext(string profileDirectory, AppConfig config) =>
        new(profileDirectory, $"http://127.0.0.1:{config.Api.Port}", Path.Combine(DataFolders.Resolve(config), "api-token"));
}
