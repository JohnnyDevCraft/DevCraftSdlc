using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.Tests.ManagerSync.Holds;

/// <summary>TEST-050 and TEST-051 (TASK-050, R9, R25): Manager's reason-coded 422 is read tolerantly.</summary>
public class ManagerRejectionParsingTests
{
    [Fact]
    public void ParsesReasonCodedRejection()
    {
        var missing = ManagerSyncErrorClassifier.Classify(422, ManagerSyncWireSamples.MissingParentRejection);

        Assert.Equal(ManagerSyncErrorKind.Validation, missing.Kind);
        var rejection = Assert.IsType<ManagerRecordRejection>(missing.Rejection);
        Assert.Equal("repos", rejection.EntityType);
        Assert.Equal(ManagerSyncWireSamples.RecordId, rejection.SourceId);
        Assert.Equal(ManagerRejectionReason.MissingParent, rejection.Reason);
        Assert.Equal("projects", rejection.ParentEntityType);
        Assert.Equal(Guid.Parse("0193a4f2-0000-7000-8000-000000000001"), rejection.ParentSourceId);
        Assert.StartsWith("Referenced projects record", missing.Message, StringComparison.Ordinal);

        var invalid = ManagerSyncErrorClassifier.Classify(422, ManagerSyncWireSamples.InvalidRecordRejection);
        Assert.Equal(ManagerRejectionReason.InvalidRecord, invalid.Rejection!.Reason);
        Assert.Equal("features", invalid.Rejection.EntityType);
        Assert.Null(invalid.Rejection.ParentEntityType);
        Assert.Null(invalid.Rejection.ParentSourceId);
    }

    [Theory]
    [InlineData("""{"message":"The name field is required.","errors":{"name":["The name field is required."]}}""")]
    [InlineData("""{"message":"x","entity_type":"repos","source_id":"abcdef01-2345-4678-9abc-def012345678","reason":"something_new"}""")]
    [InlineData("""{"message":"x","entity_type":"repos","source_id":"not-a-guid","reason":"invalid_record"}""")]
    [InlineData("""{"message":"x","source_id":"abcdef01-2345-4678-9abc-def012345678","reason":"invalid_record"}""")]
    [InlineData("""{"message":"x","entity_type":7,"source_id":"abcdef01-2345-4678-9abc-def012345678","reason":"missing_parent","parent":"projects"}""")]
    [InlineData("""<html>Bad gateway</html>""")]
    [InlineData("")]
    public void ToleratesOldAndMalformed422(string body)
    {
        var error = ManagerSyncErrorClassifier.Classify(422, body);

        Assert.Equal(ManagerSyncErrorKind.Validation, error.Kind);
        Assert.Null(error.Rejection);
    }

    [Fact]
    public void MissingParentWithoutAUsableParentKeepsTheRecordButNoParent()
    {
        var error = ManagerSyncErrorClassifier.Classify(422,
            """{"message":"x","entity_type":"repos","source_id":"abcdef01-2345-4678-9abc-def012345678","reason":"missing_parent","parent":{"entity_type":null,"source_id":null}}""");

        Assert.Equal(ManagerRejectionReason.MissingParent, error.Rejection!.Reason);
        Assert.Null(error.Rejection.ParentEntityType);
        Assert.Null(error.Rejection.ParentSourceId);
    }

    [Fact]
    public void ReadsAnInventoryPage()
    {
        var page = ManagerSyncInventoryPage.Read(ManagerSyncWireSamples.InventoryPage)!;

        Assert.Equal(2, page.Records.Count);
        Assert.Equal(ManagerSyncWireSamples.RecordId, page.Records[0].SourceId);
        Assert.True(page.Records[0].IsLive);
        Assert.False(page.Records[1].IsLive);
        Assert.Equal("deadbeef-0000-4000-8000-000000000001", page.NextCursor);
    }
}
