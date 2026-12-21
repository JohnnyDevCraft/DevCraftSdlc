namespace DevCraft.Core.Automation;

/// <summary>
/// What macOS stores about a process start: the executable path as it was typed (it may be relative) and the arguments
/// without the program name, or null when they cannot be read.
/// </summary>
public sealed record ProcArgs(string ExecutablePath, IReadOnlyList<string>? Arguments);
