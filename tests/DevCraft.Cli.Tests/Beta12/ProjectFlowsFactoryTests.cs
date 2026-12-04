using DevCraft.Cli.Agents;
using DevCraft.Cli.Projects;
using DevCraft.Core.Configuration;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>The production project flows run agents through the shell configured in the service settings (S5).</summary>
public sealed class ProjectFlowsFactoryTests
{
    private const string MissingShell = "/nonexistent/devcraft-test-shell";

    private static readonly AgentChoice Claude = new(new AgentSystem { Name = "Claude Code", Executable = "claude", Active = true, Arguments = "-p" }, null, null);

    private static AppConfig Settings() => new() { Shell = new ShellSettings { Executable = MissingShell } };

    [Fact]
    public void NoneIsUnavailable()
    {
        Assert.False(ProjectFlowsFactory.None.Available);
        Assert.True(ProjectFlowsFactory.Production.Available);
    }

    [Fact]
    public void ProductionInteractiveUsesConfiguredShell()
    {
        var console = new FakeConsoleInteraction([]);
        var tools = ProjectFlowsFactory.Production.Create(console, Settings());

        int exitCode = tools.Interactive.Launch(Claude, "p", Path.GetTempPath());

        Assert.Equal(InteractiveAgentLauncher.NotStarted, exitCode);
        Assert.Contains(console.StatusMessages, m => m.StartsWith("Could not start Claude Code", StringComparison.Ordinal) && m.Contains(MissingShell, StringComparison.Ordinal));
    }

    [Fact]
    public void ProductionHeadlessUsesConfiguredShell()
    {
        var tools = ProjectFlowsFactory.Production.Create(new FakeConsoleInteraction([]), Settings());

        var result = tools.Headless.Run(Claude, "p", Path.GetTempPath());

        Assert.False(result.Ok);
        Assert.Contains(MissingShell, result.Error);
    }
}
