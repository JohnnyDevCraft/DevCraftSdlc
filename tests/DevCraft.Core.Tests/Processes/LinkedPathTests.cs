using DevCraft.Core.ServiceControl;

namespace DevCraft.Core.Tests.Processes;

public sealed class LinkedPathTests
{
    [Fact]
    public void LinksInAnyFolder_AreResolved_AndMissingPartsAreKept()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TestDirectory();
        var real = Directory.CreateDirectory(Path.Combine(directory.Path, "real", "inner")).FullName;
        Directory.CreateSymbolicLink(Path.Combine(directory.Path, "absolute"), Path.Combine(directory.Path, "real"));
        Directory.CreateSymbolicLink(Path.Combine(directory.Path, "relative"), "absolute");

        Assert.Equal(LinkedPath.Resolve(Path.Combine(real, "gone", "file")), LinkedPath.Resolve(Path.Combine(directory.Path, "relative", "inner", "gone", "file")));
    }

    [Fact]
    public void ALinkToItself_DoesNotLoop()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TestDirectory();
        var loop = Path.Combine(directory.Path, "loop");
        File.CreateSymbolicLink(loop, loop);

        Assert.EndsWith("loop", LinkedPath.Resolve(loop));
    }

    [Fact]
    public void TrailingSeparatorsAndDots_AreRemoved()
    {
        using var directory = new TestDirectory();

        Assert.Equal(LinkedPath.Resolve(directory.Path), LinkedPath.Resolve(Path.Combine(directory.Path, "x", "..") + Path.DirectorySeparatorChar));
    }
}
