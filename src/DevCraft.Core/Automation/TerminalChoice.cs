namespace DevCraft.Core.Automation;

/// <summary>Checks the operator's terminal choice when settings are saved (Spec R3.6, TASK-033).</summary>
public static class TerminalChoice
{
    /// <summary>
    /// Null when the choice may be saved: it did not change, it is empty (the platform default), or it names a terminal
    /// detected on this computer. Otherwise the reason, with the detected terminal ids.
    /// </summary>
    public static string? Validate(string? previous, string? next, IReadOnlyList<(TerminalEntry Entry, bool Available)> discovered)
    {
        var chosen = next?.Trim() ?? "";
        if (chosen.Length == 0 || string.Equals(chosen, previous?.Trim() ?? "", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var detected = discovered.Where(t => t.Available).Select(t => t.Entry.Id).ToList();
        if (detected.Contains(chosen, StringComparer.OrdinalIgnoreCase))
        {
            return null;
        }

        var list = detected.Count == 0 ? "none" : string.Join(", ", detected);
        return $"Terminal '{chosen}' is not detected on this computer, so it was not saved. Detected terminals: {list}. Leave it empty to use the platform default.";
    }
}
