namespace DevCraft.Core.Launching;

/// <summary>
/// A program to start without waiting (WI-143 R1.8): its arguments are passed one by one, never through a shell.
/// <paramref name="UseShellExecute"/> is only for Windows shells that take no arguments and need their own console.
/// </summary>
public sealed record DetachedLaunch(string File, IReadOnlyList<string> Arguments, string WorkingDirectory, bool UseShellExecute = false)
{
    public bool Equals(DetachedLaunch? other) =>
        other is not null && File == other.File && Arguments.SequenceEqual(other.Arguments) && WorkingDirectory == other.WorkingDirectory
        && UseShellExecute == other.UseShellExecute;

    public override int GetHashCode() => HashCode.Combine(File, WorkingDirectory, UseShellExecute, Arguments.Count);
}
