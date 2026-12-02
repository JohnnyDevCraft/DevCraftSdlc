using System.Globalization;
using DevCraft.Core.Logging;

namespace DevCraft.Service.Endpoints;

/// <summary>The service log for the Settings viewer and for agents (R6.5, CL-011, CL-018, CL-021).</summary>
public static class ServiceLogEndpoints
{
    private static readonly string[] Sorts = ["start", "end", "level"];

    public static void Map(WebApplication app)
    {
        var group = app.MapGroup("/api/service-log");
        group.MapGet("/dates", (ServiceLogWriter writer) => Results.Ok(new ServiceLogReader(writer.Folder).Dates()));
        group.MapGet("", (ServiceLogWriter writer, string? date, string? from, string? to, string? level, string? contains,
            string? sort, bool? desc, int? page, int? pageSize) =>
        {
            if (!string.IsNullOrWhiteSpace(date)
                && !DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            {
                return ApiResults.Bad("date must be yyyy-MM-dd.");
            }

            if (!TryDate(from, out var fromDate) || !TryDate(to, out var toDate))
            {
                return ApiResults.Bad("from and to must be ISO 8601 dates or times.");
            }

            Microsoft.Extensions.Logging.LogLevel? levelValue = null;
            if (!string.IsNullOrWhiteSpace(level))
            {
                if (!Enum.TryParse<Microsoft.Extensions.Logging.LogLevel>(level, ignoreCase: true, out var parsed) || int.TryParse(level, out _))
                {
                    return ApiResults.Bad("level must be Trace, Debug, Information, Warning, Error or Critical.");
                }

                levelValue = parsed;
            }

            if (!string.IsNullOrWhiteSpace(sort) && !Sorts.Contains(sort.Trim(), StringComparer.OrdinalIgnoreCase))
            {
                return ApiResults.Bad("sort must be start, end or level.");
            }

            if (page < 1 || pageSize is < 1 or > 500)
            {
                return ApiResults.Bad("page must be 1 or more and pageSize between 1 and 500.");
            }

            return Results.Ok(new ServiceLogReader(writer.Folder).Query(new ServiceLogQuery
            {
                Date = date,
                From = fromDate,
                To = toDate,
                Level = levelValue,
                Contains = contains,
                Sort = sort,
                Desc = desc ?? true,
                Page = page ?? 1,
                PageSize = pageSize ?? 100,
            }));
        });
    }

    private static bool TryDate(string? text, out DateTime? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        if (!DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var parsed))
        {
            return false;
        }

        value = DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
        return true;
    }
}
