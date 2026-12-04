namespace DevCraft.Cli.Agents;

/// <summary>How a model or thinking level is shown: its value, with its display name when that differs.</summary>
public static class AgentValueLabel
{
    public static string For(string name, string value) =>
        name == value || string.IsNullOrWhiteSpace(name) ? value : $"{value} ({name})";
}
