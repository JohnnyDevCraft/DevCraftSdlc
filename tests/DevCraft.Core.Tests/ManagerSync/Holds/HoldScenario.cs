using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.Tests.ManagerSync.Holds;

/// <summary>Builds Manager's reason-coded 422 answers for the hold recovery tests (WI-151 Phase 5).</summary>
internal static class HoldScenario
{
    public static ManagerSyncResult<ManagerSyncBatchResult> MissingParent(string entityType, Guid sourceId, string parentType, Guid parentId) =>
        ManagerSyncResult<ManagerSyncBatchResult>.Failure(new ManagerSyncError(ManagerSyncErrorKind.Validation, 422,
            $"Referenced {parentType} record {parentId} has not been synchronized.",
            Rejection: new ManagerRecordRejection(entityType, sourceId, ManagerRejectionReason.MissingParent, parentType, parentId)));

    public static ManagerSyncResult<ManagerSyncBatchResult> Invalid(string entityType, Guid sourceId) =>
        ManagerSyncResult<ManagerSyncBatchResult>.Failure(new ManagerSyncError(ManagerSyncErrorKind.Validation, 422,
            "The name field is required.",
            Rejection: new ManagerRecordRejection(entityType, sourceId, ManagerRejectionReason.InvalidRecord)));

    public static ManagerSyncResult<ManagerSyncBatchResult> Reasonless() =>
        FakeManagerApi.Fail<ManagerSyncBatchResult>(ManagerSyncErrorKind.Validation, 422, "The given data was invalid.");
}
