using DevCraft.Core.Domain.ManagerSync;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// The outcome of a Manager settings update: the saved row; or field errors keyed by the request's JSON field name; or a
/// <see cref="Refusal"/> when a valid change could not be applied (for example the secret store refused to delete the
/// old token), in which case nothing was saved. <see cref="OriginChanged"/> tells that the connection was reset (R3).
/// <see cref="DirectivesTurnedOn"/> tells that remote directives went from off to on, which is announced (security review 2,
/// finding 1).
/// </summary>
public sealed record ManagerSettingsUpdateResult(
    ManagerSyncSettings? Settings,
    IReadOnlyDictionary<string, string> Errors,
    bool OriginChanged,
    string? Refusal = null,
    bool DirectivesTurnedOn = false)
{
    public bool Ok => Errors.Count == 0 && Refusal is null;

    public static ManagerSettingsUpdateResult Invalid(IReadOnlyDictionary<string, string> errors) => new(null, errors, false);

    public static ManagerSettingsUpdateResult Refused(string refusal) => new(null, new Dictionary<string, string>(), false, refusal);
}
