namespace DevCraft.Core.Automation;

/// <summary>
/// Folders only the operator may open (earlier security review of the runs folder; WI-145 Security Review finding 3): mode
/// 0700 whatever the umask, also for a folder that existed before. Windows keeps the profile's own access rules.
/// </summary>
public static class PrivateFolder
{
    public const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    /// <summary>Read and write for the operator only, for files such as logs that may hold what a command printed.</summary>
    public const UnixFileMode OwnerReadWrite = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    public static void Create(string folder)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(folder);
            return;
        }

        Directory.CreateDirectory(folder, OwnerOnly);
        File.SetUnixFileMode(folder, OwnerOnly);
    }

    /// <summary>Opens a new file for writing that only the operator can read, from its first byte.</summary>
    public static FileStream CreateFile(string path)
    {
        var options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write, Share = FileShare.ReadWrite };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = OwnerReadWrite;
        }

        var stream = new FileStream(path, options);
        if (!OperatingSystem.IsWindows())
        {
            // UnixCreateMode applies to a new file only; a log of the same name left from before is narrowed too.
            File.SetUnixFileMode(path, OwnerReadWrite);
        }

        return stream;
    }
}
