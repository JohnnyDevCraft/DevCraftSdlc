using DevCraft.Core.Automation;

namespace DevCraft.Core.Tests.AutoMerge;

/// <summary>Security Review finding 3: folders DevCraft keeps private are 0700 whatever the umask, also when they existed before.</summary>
public sealed class PrivateFolderTests : IDisposable
{
    public const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "devcraft-private-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void ANewAndAnExistingFolderAreOwnerOnly()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // Unix file modes only.
        }

        var fresh = Path.Combine(_root, "fresh");
        var old = Path.Combine(_root, "old");
        Directory.CreateDirectory(old);
        File.SetUnixFileMode(old, OwnerOnly | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);

        PrivateFolder.Create(fresh);
        PrivateFolder.Create(old);

        Assert.Equal(OwnerOnly, File.GetUnixFileMode(fresh));
        Assert.Equal(OwnerOnly, File.GetUnixFileMode(old));
    }
}
