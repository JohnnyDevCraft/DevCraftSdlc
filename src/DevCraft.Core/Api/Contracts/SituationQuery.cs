namespace DevCraft.Core.Api.Contracts;

/// <summary>The filters <c>/api/sa-log</c> and <c>/api/summaries</c> accept: text search, a date range and the parent summary.</summary>
public sealed record SituationQuery(string? Contains = null, DateTime? From = null, DateTime? To = null, Guid? SummaryId = null)
{
    /// <summary>The query string, starting with <c>?</c>, or empty when no filter is set.</summary>
    public string ToQueryString()
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(Contains))
        {
            parts.Add("contains=" + Uri.EscapeDataString(Contains.Trim()));
        }

        if (From is { } from)
        {
            parts.Add("from=" + Uri.EscapeDataString(from.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)));
        }

        if (To is { } to)
        {
            parts.Add("to=" + Uri.EscapeDataString(to.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)));
        }

        if (SummaryId is { } summaryId)
        {
            parts.Add("summaryId=" + summaryId);
        }

        return parts.Count == 0 ? "" : "?" + string.Join("&", parts);
    }
}
