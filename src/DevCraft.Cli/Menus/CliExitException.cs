namespace DevCraft.Cli.Menus;

/// <summary>The operator chose Exit from the service recovery menu; every screen unwinds to the process exit.</summary>
public sealed class CliExitException() : Exception("The operator chose to exit DevCraft.");
