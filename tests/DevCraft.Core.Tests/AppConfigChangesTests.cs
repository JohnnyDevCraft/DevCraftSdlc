using DevCraft.Core.Configuration;

namespace DevCraft.Core.Tests;

/// <summary>WI-143 R1.5, D11: the editor and terminal choices are read on every launch, so changing them needs no restart.</summary>
public class AppConfigChangesTests
{
    [Fact]
    public void EditorAndTerminalChangesNeedNoRestart()
    {
        var before = new AppConfig();
        var after = new AppConfig();
        after.Terminal.Default = "iterm2";
        after.Editor.VsCode.Id = "vscode:/Applications/Visual Studio Code.app";
        after.Editor.VsCode.Path = "/Applications/Visual Studio Code.app";

        Assert.False(AppConfigChanges.RestartRequired(before, after));
    }

    [Fact]
    public void OtherSectionsStillNeedARestart()
    {
        var after = new AppConfig();
        after.Api.Port = 6000;

        Assert.True(AppConfigChanges.RestartRequired(new AppConfig(), after));
    }
}
