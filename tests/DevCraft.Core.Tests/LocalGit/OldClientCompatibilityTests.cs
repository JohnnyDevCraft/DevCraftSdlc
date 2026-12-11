using System.Text.Json;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Tests.LocalGit;

/// <summary>
/// TEST-121 (WI-143 R11.2): JSON from this release still reads into the beta.17 record shapes, copied here, so a client
/// one release behind keeps working: every new member is appended and ignored by the old shape.
/// </summary>
public sealed class OldClientCompatibilityTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    private sealed record OldWorkItemFeature(Guid Id, string Name, FeatureStatus Status, string? Branch, string? PullRequestUrl, string Project,
        string? RepoGroup, string? WorkingCopy, bool Running);

    private sealed record OldRepoGroup(Guid Id, string Name, string Path, bool ForPrs, int SortOrder);

    [Fact]
    public void PreviousContractShapeDeserialisesNewJson()
    {
        var row = new WorkItemFeature(Guid.NewGuid(), "Solo", FeatureStatus.Approval, "feature/x", null, "Solo", "G", "/g/solo", false,
            IsActive: true, LocalOnly: true, CanMergeLocally: true, MergeLocallyReason: null, LocalMergeStatus: LocalMergeStatus.MergedManually);
        var group = new RepoGroup { Name = "G", Path = "/g", ForPrs = false, SortOrder = 2, IsLocked = true, LockNote = "release", LockedAt = DateTime.UtcNow };

        var oldRow = JsonSerializer.Deserialize<OldWorkItemFeature>(JsonSerializer.Serialize(row, Web), Web)!;
        var oldGroup = JsonSerializer.Deserialize<OldRepoGroup>(JsonSerializer.Serialize(group, Web), Web)!;

        Assert.Equal(new OldWorkItemFeature(row.Id, "Solo", FeatureStatus.Approval, "feature/x", null, "Solo", "G", "/g/solo", false), oldRow);
        Assert.Equal(("G", "/g", false, 2), (oldGroup.Name, oldGroup.Path, oldGroup.ForPrs, oldGroup.SortOrder));
    }
}
