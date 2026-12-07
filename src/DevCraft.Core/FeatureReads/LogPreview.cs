namespace DevCraft.Core.FeatureReads;

/// <summary>The start of a log entry shown in an index page (WI-8 TASK-105): at most 300 UTF-16 units, never half a pair.</summary>
public static class LogPreview
{
    public const int MaxLength = 300;

    public static string Of(string text) =>
        text.Length <= MaxLength ? text : text[..ChunkPlanner.SafeEnd(text, 0, MaxLength)];
}
