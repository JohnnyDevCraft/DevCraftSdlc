using System.Text.Json;

namespace DevCraft.Core.ManagerSync.Api;

/// <summary>
/// Turns a non-success Manager response into a <see cref="ManagerSyncError"/>. Any 5xx is a
/// <see cref="ManagerSyncErrorKind.ServerFailure"/> whatever its body says, never a revoked grant (R13).
/// </summary>
public static class ManagerSyncErrorClassifier
{
    /// <summary>Classifies a Manager API (<c>/api/v1</c>) failure. Manager's own 4xx message is kept for display.</summary>
    public static ManagerSyncError Classify(int status, string? body)
    {
        if (status >= 500)
        {
            return Fixed(ManagerSyncErrorKind.ServerFailure, status);
        }

        var json = Parse(body);
        var message = json is { } root ? Text(root, "message") : null;
        var kind = status switch
        {
            401 => ManagerSyncErrorKind.Unauthenticated,
            409 when message?.StartsWith(ManagerSyncErrorMessages.EpochChangedPrefix, StringComparison.Ordinal) == true => ManagerSyncErrorKind.EpochConflict,
            409 => ManagerSyncErrorKind.Conflict,
            413 => ManagerSyncErrorKind.PayloadTooLarge,
            422 => ManagerSyncErrorKind.Validation,
            429 => ManagerSyncErrorKind.RateLimited,
            _ when message is not null && ManagerSyncErrorMessages.ByMessage.TryGetValue((status, message), out var known) => known,
            404 => ManagerSyncErrorKind.NotFound,
            _ => ManagerSyncErrorKind.Unexpected,
        };

        if (!KeepsServerMessage(kind) || string.IsNullOrWhiteSpace(message))
        {
            return Fixed(kind, status);
        }

        return new ManagerSyncError(kind, status, message,
            kind == ManagerSyncErrorKind.Validation && json is { } errorsRoot ? ValidationErrors(errorsRoot) : null,
            kind == ManagerSyncErrorKind.Validation && json is { } rejectionRoot ? Rejection(rejectionRoot) : null);
    }

    /// <summary>
    /// Classifies a token endpoint failure. Only <c>invalid_grant</c> is <see cref="ManagerSyncErrorKind.InvalidGrant"/>
    /// (R13). <c>invalid_client</c> is the one documented exception, <see cref="ManagerSyncErrorKind.OAuthRejected"/>:
    /// Manager removed or replaced the desktop client, so no refresh can ever succeed and only a new Connect (which
    /// discovers the client again) helps. Every other 4xx, including an HTML page from a proxy or firewall during a
    /// deploy, is a <see cref="ManagerSyncErrorKind.ServerFailure"/> that backs off and keeps the grant.
    /// The message is always a fixed sentence: nothing from a token response reaches a caller (R15).
    /// </summary>
    public static ManagerSyncError ClassifyToken(int status, string? body)
    {
        var error = status is >= 500 or 429 ? null : Parse(body) is { } root ? Text(root, "error") : null;
        var kind = status switch
        {
            >= 500 => ManagerSyncErrorKind.ServerFailure,
            429 => ManagerSyncErrorKind.RateLimited,
            _ when error == ManagerSyncErrorMessages.InvalidGrant => ManagerSyncErrorKind.InvalidGrant,
            _ when error == ManagerSyncErrorMessages.InvalidClient => ManagerSyncErrorKind.OAuthRejected,
            _ => ManagerSyncErrorKind.ServerFailure,
        };
        return Fixed(kind, status);
    }

    /// <summary>
    /// Manager's text is shown only where it adds detail the kind cannot (which conflict, which field) or where it is
    /// one of the table's known sentences. Anything unrecognised gets a fixed sentence, so an unexpected body cannot leak.
    /// </summary>
    private static bool KeepsServerMessage(ManagerSyncErrorKind kind) => kind is ManagerSyncErrorKind.Conflict
        or ManagerSyncErrorKind.EpochConflict or ManagerSyncErrorKind.Validation or ManagerSyncErrorKind.NotFound
        or ManagerSyncErrorKind.ScopeMissing or ManagerSyncErrorKind.InstallationKeyMissing or ManagerSyncErrorKind.UnknownInstallation
        or ManagerSyncErrorKind.NotAuthorizedForInstallation or ManagerSyncErrorKind.Disconnected or ManagerSyncErrorKind.Disabled
        or ManagerSyncErrorKind.OwnedByOtherAccount or ManagerSyncErrorKind.DesktopClientNotConfigured;

    private static ManagerSyncError Fixed(ManagerSyncErrorKind kind, int status) => new(kind, status, ManagerSyncErrorMessages.Fixed(kind, status));

    private static JsonElement? Parse(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.ValueKind == JsonValueKind.Object ? document.RootElement.Clone() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Text(JsonElement root, string property) =>
        root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>
    /// The refused record from a reason-coded 422 (TASK-050). Read tolerantly: an unknown reason, a missing or malformed
    /// entity type or source ID gives null ("no reason code"), and an unusable parent is dropped, never an error.
    /// </summary>
    private static ManagerRecordRejection? Rejection(JsonElement root)
    {
        var reason = Text(root, "reason") switch
        {
            "missing_parent" => ManagerRejectionReason.MissingParent,
            "invalid_record" => ManagerRejectionReason.InvalidRecord,
            _ => (ManagerRejectionReason?)null,
        };
        if (reason is null || Text(root, "entity_type") is not { Length: > 0 } entityType || !Guid.TryParse(Text(root, "source_id"), out var sourceId))
        {
            return null;
        }

        if (reason != ManagerRejectionReason.MissingParent
            || !root.TryGetProperty("parent", out var parent) || parent.ValueKind != JsonValueKind.Object
            || Text(parent, "entity_type") is not { Length: > 0 } parentType || !Guid.TryParse(Text(parent, "source_id"), out var parentId))
        {
            return new ManagerRecordRejection(entityType, sourceId, reason.Value);
        }

        return new ManagerRecordRejection(entityType, sourceId, reason.Value, parentType, parentId);
    }

    private static IReadOnlyDictionary<string, IReadOnlyList<string>>? ValidationErrors(JsonElement root)
    {
        if (!root.TryGetProperty("errors", out var errors) || errors.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return errors.EnumerateObject().ToDictionary(
            field => field.Name,
            field => (IReadOnlyList<string>)(field.Value.ValueKind == JsonValueKind.Array
                ? field.Value.EnumerateArray().Where(m => m.ValueKind == JsonValueKind.String).Select(m => m.GetString()!).ToList()
                : []));
    }
}
