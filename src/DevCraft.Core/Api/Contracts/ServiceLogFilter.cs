namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// Query for <c>GET /api/service-log</c>. <see cref="Level"/> is an exact match; <see cref="Sort"/> is start, end or
/// level; <see cref="PageSize"/> is capped at <see cref="MaxPageSize"/>.
/// </summary>
public sealed record ServiceLogFilter(
    string? Date = null,
    string? Level = null,
    string? Contains = null,
    string? Sort = null,
    bool Desc = true,
    int Page = 1,
    int PageSize = ServiceLogFilter.DefaultPageSize)
{
    public const int DefaultPageSize = 50;
    public const int MaxPageSize = 500;

    /// <summary>The query string the service reads, with the page size clamped to 1..500.</summary>
    public string ToQuery()
    {
        List<string> parts = [];
        Add(parts, "date", Date);
        Add(parts, "level", Level);
        Add(parts, "contains", Contains);
        Add(parts, "sort", Sort);
        parts.Add($"desc={(Desc ? "true" : "false")}");
        parts.Add($"page={Math.Max(1, Page)}");
        parts.Add($"pageSize={Math.Clamp(PageSize, 1, MaxPageSize)}");
        return string.Join('&', parts);
    }

    private static void Add(List<string> parts, string name, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            parts.Add($"{name}={Uri.EscapeDataString(value.Trim())}");
        }
    }
}
