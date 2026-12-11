using DevCraft.Core.Automation;
using DevCraft.Core.Launching;

namespace DevCraft.Core.Tests.Launching;

/// <summary>WI-143 R1.8, TEST-023: VS Code opens the folder as one argument to the resolved install, never through a shell or code.cmd.</summary>
public class VsCodeLaunchArgumentsTests
{
    [Theory]
    [InlineData("/Users/me/My Repos/api")]
    [InlineData("/tmp/a;b&c$`'\"%")]
    [InlineData("/tmp/-rf")]
    public void MacOpensBundleWithOpenA(string path)
    {
        var install = new EditorInstall("vscode:/Applications/Visual Studio Code.app", "Visual Studio Code", "/Applications/Visual Studio Code.app", "Visual Studio Code");

        var launch = FolderLaunch.VsCode(TerminalPlatform.MacOS, install, path);

        Assert.Equal("/usr/bin/open", launch.File);
        Assert.Equal(["-a", "/Applications/Visual Studio Code.app", path], launch.Arguments);
        Assert.False(launch.UseShellExecute);
    }

    [Fact]
    public void MacPlainBinaryIsRunDirectly()
    {
        var install = new EditorInstall("vscode:/opt/code/bin/code", "Visual Studio Code", "/opt/code/bin/code", "Visual Studio Code");

        var launch = FolderLaunch.VsCode(TerminalPlatform.MacOS, install, "/r");

        Assert.Equal("/opt/code/bin/code", launch.File);
        Assert.Equal(["/r"], launch.Arguments);
    }

    [Theory]
    [InlineData(@"C:\Users\me\My Repos\api")]
    [InlineData(@"C:\tmp\a&b;%PATH%")]
    public void WindowsRunsCodeExeWithFolderAsOneArgument(string path)
    {
        var exe = @"C:\Users\me\AppData\Local\Programs\Microsoft VS Code\Code.exe";
        var install = new EditorInstall("vscode:" + exe, "Visual Studio Code", exe, "Visual Studio Code");

        var launch = FolderLaunch.VsCode(TerminalPlatform.Windows, install, path);

        Assert.Equal(exe, launch.File);
        Assert.Equal([path], launch.Arguments);
        Assert.False(launch.UseShellExecute);
    }

    [Fact]
    public void LinuxRunsResolvedCode()
    {
        var install = new EditorInstall("vscode:/usr/share/code/bin/code", "Visual Studio Code", "/usr/share/code/bin/code", "Visual Studio Code");

        var launch = FolderLaunch.VsCode(TerminalPlatform.Linux, install, "/home/me/a b");

        Assert.Equal("/usr/share/code/bin/code", launch.File);
        Assert.Equal(["/home/me/a b"], launch.Arguments);
    }
}
