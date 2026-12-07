using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using DevCraft.Core.Domain;

namespace DevCraft.Core.FeatureReads;

/// <summary>A validated log index query (WI-8 R2.1).</summary>
public sealed record LogIndexRequest(
    int Limit = LogIndexRequest.DefaultLimit,
    LogType? Type = null,
    FeatureStatus? Status = null,
    string? Author = null,
    string? Origin = null,
    LogBound? After = null,
    LogBound? Before = null,
    bool Descending = true,
    string? Cursor = null)
{
    public const int DefaultLimit = 20;
    public const int MaxLimit = 50;

    public static LogIndexRequest Default { get; } = new();

    /// <summary>
    /// Identifies the filter and order a cursor was issued for, so a cursor reused with another filter is refused. The
    /// page size is left out: an agent may change it between pages.
    /// </summary>
    public string FilterHash()
    {
        var normalized = string.Join('|', Type?.ToString() ?? "", Status?.ToString() ?? "", Author ?? "", Origin ?? "",
            After?.ToString() ?? "", Before?.ToString() ?? "", Descending ? "desc" : "asc");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)), 0, 8);
    }

    /// <summary>Parses the query string values; a bad value gives a short reason.</summary>
    public static bool TryParse(string? limit, string? type, string? status, string? author, string? origin, string? after,
        string? before, string? order, string? cursor, out LogIndexRequest request, out string error)
    {
        request = Default;
        error = "";
        var size = DefaultLimit;
        if (limit is not null && (!int.TryParse(limit, NumberStyles.None, CultureInfo.InvariantCulture, out size) || size < 1 || size > MaxLimit))
        {
            error = $"limit must be a whole number from 1 to {MaxLimit}.";
            return false;
        }

        if (!TryEnum<LogType>(type, out var logType))
        {
            error = $"type must be one of {string.Join(", ", Enum.GetNames<LogType>())}.";
            return false;
        }

        if (!TryEnum<FeatureStatus>(status, out var featureStatus))
        {
            error = $"status must be one of {string.Join(", ", Enum.GetNames<FeatureStatus>())}.";
            return false;
        }

        var authorValue = string.IsNullOrWhiteSpace(author) ? null : author.Trim().ToLowerInvariant();
        if (authorValue is not null && !LogAuthorFilter.All.Contains(authorValue))
        {
            error = $"author must be one of {string.Join(", ", LogAuthorFilter.All)}.";
            return false;
        }

        var orderValue = string.IsNullOrWhiteSpace(order) ? "desc" : order.Trim().ToLowerInvariant();
        if (orderValue is not ("desc" or "asc"))
        {
            error = "order must be desc or asc.";
            return false;
        }

        if (!LogBound.TryParse(after, out var afterBound) || !LogBound.TryParse(before, out var beforeBound))
        {
            error = "after and before must be a log ID of this Feature or an ISO 8601 date.";
            return false;
        }

        request = new LogIndexRequest(size, logType, featureStatus, authorValue, string.IsNullOrWhiteSpace(origin) ? null : origin.Trim(),
            afterBound, beforeBound, orderValue == "desc", string.IsNullOrEmpty(cursor) ? null : cursor);
        return true;
    }

    private static bool TryEnum<T>(string? text, out T? value) where T : struct, Enum
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        if (Enum.TryParse<T>(text.Trim(), ignoreCase: true, out var parsed) && Enum.IsDefined(parsed) && !int.TryParse(text, out _))
        {
            value = parsed;
            return true;
        }

        return false;
    }
}
