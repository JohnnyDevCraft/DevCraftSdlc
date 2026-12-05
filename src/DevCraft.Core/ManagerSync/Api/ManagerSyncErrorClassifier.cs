namespace DevCraft.Core.ManagerSync.Api;

/// <summary>Turns a non-success Manager response into a <see cref="ManagerSyncError"/>.</summary>
public static class ManagerSyncErrorClassifier
{
    public static ManagerSyncError Classify(int status, string? body) =>
        new(ManagerSyncErrorKind.ServerFailure, status, $"Manager answered HTTP {status}.");

    public static ManagerSyncError ClassifyToken(int status, string? body) =>
        new(ManagerSyncErrorKind.ServerFailure, status, $"Manager's token endpoint answered HTTP {status}.");
}
