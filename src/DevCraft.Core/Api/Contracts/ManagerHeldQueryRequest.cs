using System.Text;
using DevCraft.Core.Domain.ManagerSync;

namespace DevCraft.Core.Api.Contracts;

/// <summary>The query string of <c>GET /api/manager/held</c> for the typed client (WI-151 TASK-104). Unset filters are left out.</summary>
public sealed record ManagerHeldQueryRequest(
    ManagerSyncEntityType? Type = null,
    Guid? ProjectId = null,
    string? Reason = null,
    ManagerHoldKind? Kind = null,
    string? Text = null,
    string? Cursor = null,
    int? PageSize = null)
{
    public string ToQueryString()
    {
        var parts = new List<string>();
        Add(parts, "type", Type?.ToString());
        Add(parts, "projectId", ProjectId?.ToString());
        Add(parts, "reason", Reason);
        Add(parts, "kind", Kind?.ToString());
        Add(parts, "text", Text);
        Add(parts, "cursor", Cursor);
        Add(parts, "pageSize", PageSize?.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return parts.Count == 0 ? "" : new StringBuilder("?").AppendJoin('&', parts).ToString();
    }

    private static void Add(List<string> parts, string name, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            parts.Add($"{name}={Uri.EscapeDataString(value.Trim())}");
        }
    }
}
