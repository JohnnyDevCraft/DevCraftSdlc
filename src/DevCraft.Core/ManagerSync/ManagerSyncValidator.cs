using System.Text;
using System.Text.RegularExpressions;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync.Dtos;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Pre-send checks of Manager's required fields and limits (Research T1, R22). A failure becomes the record's held reason;
/// a record whose parent is held is held too (R25a), because Manager rejects a child whose parent it has not received.
/// A placeholder URL is never sent: a project without a remote URL is held instead.
/// </summary>
public static partial class ManagerSyncValidator
{
    public const string RemoteUrlRequired = "Manager requires a remote repo URL (WI-129)";

    /// <summary>An opted-in local-only Project waits until Manager offers <c>local-only-projects</c> (WI-151 R18).</summary>
    public const string LocalOnlyNeedsUpgrade = "Manager must be upgraded to accept local-only projects";

    private const string WaitsPrefix = "Waits for a held ";

    /// <summary>The reason Manager would reject the record on its own fields, or null when it would accept it.</summary>
    public static string? CheckOwn(object dto) => CheckOwn(dto, ManagerSyncPolicy.None);

    /// <summary>
    /// As <see cref="CheckOwn(object)"/>, for this Manager's capabilities (WI-151 TASK-081): an opted-in local-only Project
    /// is valid only when Manager offers <c>local-only-projects</c>, and is held for an upgrade otherwise.
    /// </summary>
    public static string? CheckOwn(object dto, ManagerSyncPolicy policy) => dto switch
    {
        ProjectDto { LocalOnly: true } p => !policy.AcceptsLocalOnlyProjects ? LocalOnlyNeedsUpgrade
            : Required("name", p.Name, ManagerSyncLimits.ProjectName),
        ProjectDto p => IsBlank(p.RemoteRepoUrl) ? RemoteUrlRequired
            : Required("name", p.Name, ManagerSyncLimits.ProjectName) ?? Max("remote repo url", p.RemoteRepoUrl, ManagerSyncLimits.RemoteRepoUrl),
        RepoGroupDto g => Required("name", g.Name, ManagerSyncLimits.RepoGroupName),
        RepoDto r => Required("folder name", r.FolderName, ManagerSyncLimits.FolderName),
        WorkItemDto w => Required("name", w.Name, ManagerSyncLimits.WorkItemName)
            ?? Max("external id", w.ExternalId, ManagerSyncLimits.ExternalId)
            ?? Max("external url", w.ExternalUrl, ManagerSyncLimits.ExternalUrl),
        FeatureDto f => Required("name", f.Name, ManagerSyncLimits.FeatureName)
            ?? Max("branch", f.Branch, ManagerSyncLimits.Branch)
            ?? Max("pull request url", f.PullRequestUrl, ManagerSyncLimits.PullRequestUrl),
        FeatureDocDto d => Encoding.UTF8.GetByteCount(d.Contents) > ManagerSyncLimits.MaxDocumentBytes
            ? $"contents exceeds {ManagerSyncLimits.MaxDocumentBytes} bytes"
            : null,
        WorkItemProjectDto or FeatureLogDto => null,
        _ => throw new ArgumentException($"Not a Manager DTO: {dto.GetType().Name}", nameof(dto)),
    };

    /// <summary>
    /// The reason a child is held because <paramref name="parentType"/> is held. The remote URL reason is passed on as
    /// it is (R25a); any other reason names the held parent once, however deep the chain.
    /// </summary>
    public static string ForDependent(ManagerSyncEntityType parentType, string parentReason) =>
        parentReason == RemoteUrlRequired || parentReason.StartsWith(WaitsPrefix, StringComparison.Ordinal)
            ? parentReason
            : $"{WaitsPrefix}{ManagerSyncEntityTypes.Label(parentType)}: {parentReason}";

    /// <summary>
    /// True for a reason this validator produces. These are worked out again on every scan; any other reason was set
    /// from a Manager response (422, 413, repeated 5xx) and stays until the record changes.
    /// </summary>
    public static bool IsValidatorReason(string reason) =>
        reason == RemoteUrlRequired || reason == LocalOnlyNeedsUpgrade || reason.StartsWith(WaitsPrefix, StringComparison.Ordinal) || OwnReasonPattern().IsMatch(reason);

    private static string? Required(string field, string? value, int max) =>
        IsBlank(value) ? $"{field} is required" : Max(field, value, max);

    private static string? Max(string field, string? value, int max) =>
        value is not null && Characters(value) > max ? $"{field} exceeds {max} characters" : null;

    /// <summary>Code points, as PHP's <c>mb_strlen</c> counts; never more than the UTF-16 length.</summary>
    private static int Characters(string value) => value.Length <= 1 ? value.Length : value.EnumerateRunes().Count();

    /// <summary>Laravel's <c>required</c> fails on null and on strings that PHP's <c>trim</c> leaves empty.</summary>
    private static bool IsBlank(string? value) => value is null || value.Trim(' ', '\t', '\n', '\r', '\0', '\v').Length == 0;

    [GeneratedRegex(@"^[a-z ]+ (is required|exceeds \d+ (characters|bytes))$")]
    private static partial Regex OwnReasonPattern();
}
