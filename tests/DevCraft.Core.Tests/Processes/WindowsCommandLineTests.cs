using DevCraft.Core.Automation;

namespace DevCraft.Core.Tests.Processes;

/// <summary>The Windows quoting rules, checked on every platform; the program path is never in the list.</summary>
public sealed class WindowsCommandLineTests
{
    [Theory]
    [InlineData("""C:\d\devcraft-service.exe""", new string[0])]
    [InlineData("""C:\d\devcraft-service.exe mcp""", new[] { "mcp" })]
    [InlineData("""  "C:\My Apps\devcraft-service.exe"  mcp   --x """, new[] { "mcp", "--x" })]
    [InlineData("""s.exe "two words" plain""", new[] { "two words", "plain" })]
    [InlineData("""s.exe say \"hi\" "a \"b\" c" """, new[] { "say", "\"hi\"", "a \"b\" c" })]
    [InlineData("""s.exe "C:\folder\\" next""", new[] { """C:\folder\""", "next" })]
    [InlineData("""s.exe a\\b C:\x\y""", new[] { """a\\b""", """C:\x\y""" })]
    [InlineData("""s.exe "" last""", new[] { "", "last" })]
    [InlineData("""s.exe "a""b" """, new[] { "a\"b" })]
    [InlineData("s.exe\tmcp", new[] { "mcp" })]
    public void Arguments_FollowTheWindowsRules(string commandLine, string[] expected) =>
        Assert.Equal(expected, WindowsCommandLine.Arguments(commandLine));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void NoCommandLine_IsUnreadable(string? commandLine) => Assert.Null(WindowsCommandLine.Arguments(commandLine));
}
