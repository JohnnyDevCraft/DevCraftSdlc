using DevCraft.Core.Api.Contracts;

namespace DevCraft.Cli.Settings;

/// <summary>A terminal as the settings screens list it: name, id, and a warning when its window may stay open.</summary>
public static class TerminalLabel
{
    public static string For(TerminalInfo terminal) =>
        terminal.Close == "Limited" ? $"{terminal.Name} ({terminal.Id}, window may stay open)" : $"{terminal.Name} ({terminal.Id})";
}
