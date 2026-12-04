using DevCraft.Cli.Settings;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>Writing the desktop agent instructions to a file: cancel, invalid paths and appending to an existing Codex config.</summary>
public sealed class AgentInstructionsFileTests : IDisposable
{
    private const string Toml = "[mcp_servers.devcraft]\ncommand = \"devcraft\"";

    private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "devcraft-instructions-" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static FakeApi Api() => new FakeApi().On("GET", "/api/agent-instructions", new
    {
        text = "instructions text",
        mcp = new { command = "devcraft", arguments = new[] { "mcp" }, json = "{\"mcpServers\":{}}", codexToml = Toml },
    });

    private static void Run(FakeApi api, FakeConsoleInteraction console) =>
        new AgentInstructionsScreen(CliSessions.Create(api, console)).Run();

    [Fact]
    public void CancelWritesNothing()
    {
        var console = new FakeConsoleInteraction([], [AgentInstructionsScreen.WriteText, AgentInstructionsScreen.Back]);
        console.EnqueueValueEdit(Path.Combine(_folder, "never.md"), saved: false);

        Run(Api(), console);

        Assert.False(File.Exists(Path.Combine(_folder, "never.md")));
        Assert.Contains("Nothing was written.", console.StatusMessages);
    }

    [Fact]
    public void TomlAppendedToExistingConfig()
    {
        var config = Path.Combine(_folder, "config.toml");
        File.WriteAllText(config, "model = \"o3\"\n");
        var console = new FakeConsoleInteraction([], [AgentInstructionsScreen.WriteToml, AgentInstructionsScreen.AppendToFile, AgentInstructionsScreen.Back]);
        console.EnqueueValueEdit(config);

        Run(Api(), console);

        Assert.Equal($"model = \"o3\"\n\n{Toml}\n", File.ReadAllText(config));
        Assert.Equal([AgentInstructionsScreen.AppendToFile, AgentInstructionsScreen.ReplaceFile, AgentInstructionsScreen.LeaveFile], console.SelectChoices[1]);
    }

    [Fact]
    public void TomlNotAppendedTwice()
    {
        var config = Path.Combine(_folder, "config.toml");
        File.WriteAllText(config, $"model = \"o3\"\n\n{Toml}\n");
        var console = new FakeConsoleInteraction([], [AgentInstructionsScreen.WriteToml, AgentInstructionsScreen.AppendToFile, AgentInstructionsScreen.Back]);
        console.EnqueueValueEdit(config);

        Run(Api(), console);

        Assert.Equal($"model = \"o3\"\n\n{Toml}\n", File.ReadAllText(config));
        Assert.Contains(console.StatusMessages, m => m.Contains("already has [mcp_servers.devcraft]"));
    }

    [Fact]
    public void InvalidPathReported()
    {
        var console = new FakeConsoleInteraction([], [AgentInstructionsScreen.WriteText, AgentInstructionsScreen.Back]);
        console.EnqueueValueEdit("bad\0name.md");

        Run(Api(), console);

        Assert.Contains(console.StatusMessages, m => m.Contains("is not a valid file path"));
    }
}
