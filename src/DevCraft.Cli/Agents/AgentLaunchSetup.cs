using DevCraft.Cli.Menus;
using DevCraft.Core.Automation;
using DevCraft.Core.Configuration;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Agents;

/// <summary>
/// What every agent launch starts from: the configured Agent Systems and the service settings, loaded together, and
/// the operator's shell built from <c>settings.Shell</c>. One place, so no flow drifts to a different shell or skips
/// the empty-settings check.
/// </summary>
public sealed record AgentLaunchSetup(IReadOnlyList<AgentSystem> Systems, AppConfig Settings)
{
    public const string NoSettings = "The service returned no settings; nothing was launched.";

    /// <summary>Loads the systems and settings; reports why and returns null when either can't be read.</summary>
    public static AgentLaunchSetup? Load(CliSession session)
    {
        var systems = session.Call(ct => session.Client.GetAgentSystemsAsync(ct));
        var settings = session.Call(ct => session.Client.GetSettingsAsync(ct));
        if (!systems.IsSuccess || !settings.IsSuccess)
        {
            session.Report(systems.IsSuccess ? settings : systems);
            return null;
        }

        if (settings.Value is null)
        {
            session.Console.WriteStatus(NoSettings);
            return null;
        }

        return new AgentLaunchSetup(systems.Value ?? [], settings.Value);
    }

    /// <summary>The operator's shell as configured in the service settings.</summary>
    public static OperatorShell ShellFor(AppConfig? settings) => new(settings?.Shell?.Executable);

    /// <summary>An interactive launcher that runs agents in this terminal through the configured shell.</summary>
    public static InteractiveAgentLauncher LauncherFor(AppConfig? settings, IConsoleInteraction console)
    {
        OperatorShell shell = ShellFor(settings);
        return new InteractiveAgentLauncher(new ShellInteractiveProcessRunner(shell), shell, console);
    }

    public OperatorShell Shell => ShellFor(Settings);

    /// <summary>Asks for the Agent System, model and level, preselected from the settings.</summary>
    public AgentChoice? Choose(IConsoleInteraction console, string title) =>
        new AgentSelectionPrompt(console).Choose(Systems, Settings, title);
}
