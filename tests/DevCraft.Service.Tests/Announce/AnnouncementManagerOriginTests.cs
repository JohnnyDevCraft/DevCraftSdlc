using DevCraft.Core.Announce;
using DevCraft.Core.Domain;
using DevCraft.Core.ManagerSync.Directives;
using DevCraft.Service.Tests.ManagerSync.Directives;

namespace DevCraft.Service.Tests.Announce;

/// <summary>A directive's changes are the Manager's, through the executor and the shared operations (WI-140 R5.2, Analysis A6).</summary>
[Collection("Service")]
public sealed class AnnouncementManagerOriginTests(DirectiveServiceFactory factory) : IClassFixture<DirectiveServiceFactory>
{
    private readonly DirectiveHarness _h = new(factory);

    [Fact]
    public async Task Manager_Directive_OneEventOriginManager()
    {
        using var recorder = new AnnouncementRecorder(factory);
        Guid id;
        using (ChangeScope.Enter(new ChangeScope(AnnounceOrigin.Silent)))
        {
            id = _h.SeedWorkItem(WorkItemStatus.Unapproved);
        }

        await _h.RunAsync(FakeDirectives.WorkItem(ManagerDirectiveTypes.MarkWorkItemReady, id));

        var fact = Assert.Single(recorder.For(id), e => e.Fact == AnnouncementFact.StatusChange);
        Assert.Equal(AnnounceOrigin.Manager, fact.Origin);
        Assert.Equal((WorkItemStatus?)WorkItemStatus.Ready, fact.WorkItemTo);
    }
}
