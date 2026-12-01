using DevCraft.Core.Automation;

namespace DevCraft.Core.Tests;

public class OperatorShellTests
{
    [Fact]
    public void Arguments_Unix_UseLoginInteractiveShell()
    {
        var shell = new OperatorShell("/bin/zsh", windows: false);

        Assert.Equal(["-l", "-i", "-c", "gh pr list"], shell.Arguments("gh pr list"));
        Assert.Equal("/bin/zsh", shell.Executable);
    }

    [Fact]
    public void Arguments_Windows_LoadProfile()
    {
        var shell = new OperatorShell("pwsh", windows: true);

        var arguments = shell.Arguments("gh pr list");

        Assert.DoesNotContain("-NoProfile", arguments);
        Assert.Equal("gh pr list", arguments[^1]);
    }

    [Theory]
    [InlineData(false, "it's", "'it'\\''s'")]
    [InlineData(true, "it's", "'it''s'")]
    public void Quote_EscapesSingleQuotes(bool windows, string value, string expected)
    {
        Assert.Equal(expected, new OperatorShell("sh", windows).Quote(value));
    }

    [Fact]
    public async Task RunAsync_RealShell_CapturesOutput()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TestDirectory();
        var result = await new OperatorShell("/bin/sh", windows: false).RunAsync("echo hello", directory.Path);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("hello", result.Output);
    }
}
