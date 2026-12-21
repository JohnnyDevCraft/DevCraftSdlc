using DevCraft.Core.ServiceControl;

namespace DevCraft.Core.Tests.ServiceControl;

/// <summary>Paths are compared after resolving them, never by name alone (WI-160 R1).</summary>
public sealed class ServiceExecutableMatchTests
{
    private static readonly string Folder = Path.GetFullPath("/opt/devcraft");

    private static ServiceExecutableMatch Match(bool windows = false, bool ignoreCase = false) =>
        new(Path.Combine(Folder, windows ? "devcraft-service.exe" : "devcraft-service"), ignoreCase || windows, acceptRenamed: windows);

    [Fact]
    public void SameFile_ByRelativeOrRepeatedSeparators_Matches()
    {
        var match = Match();

        Assert.True(match.Matches(Path.Combine(Folder, "devcraft-service")));
        Assert.True(match.Matches(Path.Combine(Folder, "x", "..", ".", "devcraft-service")));
        Assert.True(new ServiceExecutableMatch(Folder + "//devcraft-service", false, false).Matches(Path.Combine(Folder, "devcraft-service")));
    }

    [Fact]
    public void OtherFolderNameOrNothing_DoesNotMatch()
    {
        var match = Match();

        Assert.False(match.Matches(null));
        Assert.False(match.Matches(""));
        Assert.False(match.Matches("devcraft-service"));
        Assert.False(match.Matches(Path.Combine(Folder, "sub", "devcraft-service")));
        Assert.False(match.Matches(Path.Combine(Folder, "devcraft-service.old")));
        Assert.False(match.Matches(Path.Combine(Folder, "devcraft")));
    }

    [Fact]
    public void LetterCase_CountsOnlyWhereTheSystemSaysSo()
    {
        var other = Path.Combine(Folder.ToUpperInvariant(), "DevCraft-Service");

        Assert.False(Match().Matches(other));
        Assert.True(Match(ignoreCase: true).Matches(other));
    }

    [Fact]
    public void WindowsRenamedBinary_MatchesInTheSameFolderOnly()
    {
        var renamed = $".devcraft-service.exe.{Guid.NewGuid()}.old";
        var match = Match(windows: true);

        Assert.True(match.Matches(Path.Combine(Folder, renamed)));
        Assert.False(match.Matches(Path.Combine(Folder, "sub", renamed)));
        Assert.False(match.Matches(Path.Combine(Folder, ".devcraft-service.exe.notes.old")));
        Assert.False(match.Matches(Path.Combine(Folder, $".devcraft.exe.{Guid.NewGuid()}.old")));
        Assert.False(Match().Matches(Path.Combine(Folder, renamed)));
    }

    [Fact]
    public void TargetFileThatIsALink_MatchesItsTarget()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TestDirectory();
        var file = Path.Combine(directory.Path, "service-2.0");
        File.WriteAllText(file, "");
        var link = Path.Combine(directory.Path, "devcraft-service");
        File.CreateSymbolicLink(link, file);

        Assert.True(ServiceExecutableMatch.For(link).Matches(LinkedPath.Resolve(file)));
    }
}
