using DevCraft.Core.Automation;
using DevCraft.Core.Configuration;

namespace DevCraft.Cli;

/// <summary>
/// The desktop agent instructions the CLI menu prints. The text comes from the shared Core preamble (R2.5, CL-004), the
/// same one behind the UI's Desktop Agent Instructions page; the CLI adds file-based situational awareness when the
/// profile uses it.
/// </summary>
public static class DesktopAgentInstructionsBuilder
{
    public static string Build(string profileDirectory) => Build(profileDirectory, ServiceContext(profileDirectory));

    public static string Build(string profileDirectory, PreambleContext context) =>
        DevCraftAgentPreamble.DesktopInstructions(context, SituationPromptContextBuilder.Build(profileDirectory));

    /// <summary>The installed service's API URL and token file, from its AppConfig.json.</summary>
    private static PreambleContext ServiceContext(string profileDirectory)
    {
        AppConfig config;
        try
        {
            config = AppConfigStore.Load(DataFolders.AppConfigPath());
        }
        catch (Exception)
        {
            config = new AppConfig();
        }

        return new PreambleContext(profileDirectory, $"http://127.0.0.1:{config.Api.Port}", Path.Combine(DataFolders.Resolve(config), "api-token"));
    }
}
