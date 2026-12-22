namespace DevCraft.Core.ServiceControl;

/// <summary>
/// Whether a process runs one install folder's service executable (WI-160 R1). Full paths are compared after resolving their
/// links. On Windows the installer renames a running binary to <c>.devcraft-service.exe.&lt;guid&gt;.old</c> in the same
/// folder; that is still this install's service.
/// </summary>
public sealed class ServiceExecutableMatch
{
    private const string RenamedSuffix = ".old";

    private readonly StringComparison _comparison;
    private readonly bool _acceptRenamed;
    private readonly string _folder;
    private readonly string _name;
    private readonly string _target;

    public ServiceExecutableMatch(string serviceExecutable, bool ignoreCase, bool acceptRenamed)
    {
        _comparison = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        _acceptRenamed = acceptRenamed;
        var full = Path.GetFullPath(serviceExecutable);
        _name = Path.GetFileName(full);
        _folder = LinkedPath.Resolve(Path.GetDirectoryName(full)!);
        _target = LinkedPath.Resolve(full);
    }

    public static ServiceExecutableMatch For(string serviceExecutable) =>
        new(serviceExecutable, ignoreCase: !OperatingSystem.IsLinux(), acceptRenamed: OperatingSystem.IsWindows());

    /// <summary>Whether a program is some install's service, going by its file name only. Never a reason to end it.</summary>
    public static bool HasServiceName(string? executable, string serviceExecutable) =>
        executable is not null
        && For(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(executable))!, Path.GetFileName(serviceExecutable))).Matches(executable);

    public bool Matches(string? executable)
    {
        if (string.IsNullOrEmpty(executable) || !Path.IsPathRooted(executable))
        {
            return false;
        }

        // The name is only a cheap first check: resolving the links of every process on the computer is not.
        var name = Path.GetFileName(executable);
        if (!Same(name, _name) && !Same(name, Path.GetFileName(_target)) && !IsRenamed(name))
        {
            return false;
        }

        var full = Path.GetFullPath(executable);
        return Same(LinkedPath.Resolve(full), _target)
               || (Same(LinkedPath.Resolve(Path.GetDirectoryName(full)!), _folder) && (Same(name, _name) || IsRenamed(name)));
    }

    private bool Same(string left, string right) => string.Equals(left, right, _comparison);

    private bool IsRenamed(string name)
    {
        var prefix = $".{_name}.";
        return _acceptRenamed
               && name.Length > prefix.Length + RenamedSuffix.Length
               && name.StartsWith(prefix, _comparison)
               && name.EndsWith(RenamedSuffix, _comparison)
               && Guid.TryParse(name[prefix.Length..^RenamedSuffix.Length], out _);
    }
}
