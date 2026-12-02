using System.Text.Json;
using DevCraft.Core.Configuration;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Situation;

/// <summary>
/// The summary hierarchy of each situation scale (R5.1). Weeks: entries → Weekly → Month → Quarterly → Annually.
/// Sprint: entries → Sprint → Quarterly → Annually.
/// </summary>
public static class SummaryLevels
{
    private static readonly SummaryType[] WeekLevels = [SummaryType.Weekly, SummaryType.Month, SummaryType.Quarterly, SummaryType.Annually];
    private static readonly SummaryType[] SprintLevels = [SummaryType.Sprint, SummaryType.Quarterly, SummaryType.Annually];

    public static IReadOnlyList<SummaryType> For(string? scale) =>
        SituationSettings.NormalizeScale(scale) == SituationSettings.Sprint ? SprintLevels : WeekLevels;

    public static bool IsValid(SummaryType level, string? scale) => For(scale).Contains(level);

    /// <summary>The summary level a level rolls up, or null when it summarizes log entries.</summary>
    public static SummaryType? SourceOf(SummaryType level, string? scale)
    {
        var levels = For(scale);
        var index = levels.ToList().IndexOf(level);
        return index <= 0 ? null : levels[index - 1];
    }
}

/// <summary>What a Summary run captured at start (ANALYSIS-004): its level and the exact source ids.</summary>
public sealed record SummaryRunPayload(SummaryType Level, string Scale, bool FromEntries, IReadOnlyList<Guid> SourceIds)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static SummaryRunPayload? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<SummaryRunPayload>(json, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
