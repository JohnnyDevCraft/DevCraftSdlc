using DevCraft.Core.Automation;

namespace DevCraft.Core.Tests.Processes;

/// <summary>What the Linux process table reads from <c>/proc</c>, over a fake folder.</summary>
public sealed class LinuxProcFilesTests : IDisposable
{
    private readonly TestDirectory _proc = new();

    public void Dispose() => _proc.Dispose();

    private LinuxProcFiles With(int pid, string? exe, string? cmdline)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_proc.Path, pid.ToString())).FullName;
        if (exe is not null)
        {
            File.CreateSymbolicLink(Path.Combine(folder, "exe"), exe);
        }

        if (cmdline is not null)
        {
            File.WriteAllText(Path.Combine(folder, "cmdline"), cmdline);
        }

        return new LinuxProcFiles(_proc.Path);
    }

    [Theory]
    [InlineData("/home/u/.DevCraft/devcraft-service", "/home/u/.DevCraft/devcraft-service")]
    [InlineData("/home/u/.DevCraft/devcraft-service (deleted)", "/home/u/.DevCraft/devcraft-service")]
    public void ExecutablePath_IsTheLink_WithoutTheDeletedMark(string link, string expected)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        Assert.Equal(expected, With(7, link, null).ExecutablePath(7));
    }

    [Theory]
    [InlineData("devcraft-service\0mcp\0two words\0", new[] { "mcp", "two words" })]
    [InlineData("devcraft-service\0\0x\0", new[] { "", "x" })]
    [InlineData("devcraft-service\0", new string[0])]
    public void Arguments_AreSplitOnNul_WithoutTheProgramName(string cmdline, string[] expected) =>
        Assert.Equal(expected, With(7, null, cmdline).Arguments(7));

    [Fact]
    public void EmptyOrMissingFiles_AreUnreadable()
    {
        var files = With(7, null, "");

        Assert.Null(files.Arguments(7));
        Assert.Null(files.ExecutablePath(7));
        Assert.Null(files.Arguments(8));
        Assert.Null(files.ExecutablePath(8));
    }
}
