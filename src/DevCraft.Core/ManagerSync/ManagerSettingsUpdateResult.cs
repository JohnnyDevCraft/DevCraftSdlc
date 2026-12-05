using DevCraft.Core.Domain.ManagerSync;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// The outcome of a Manager settings update: the saved row, or field errors keyed by the request's JSON field name.
/// <see cref="OriginChanged"/> tells that the connection was reset (R3).
/// </summary>
public sealed record ManagerSettingsUpdateResult(ManagerSyncSettings? Settings, IReadOnlyDictionary<string, string> Errors, bool OriginChanged)
{
    public bool Ok => Errors.Count == 0;

    public static ManagerSettingsUpdateResult Invalid(IReadOnlyDictionary<string, string> errors) => new(null, errors, false);
}
