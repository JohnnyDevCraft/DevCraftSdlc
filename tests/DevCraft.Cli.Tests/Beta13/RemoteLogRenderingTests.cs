using System.Text.Json;
using DevCraft.Cli.Board;
using DevCraft.Cli.Tests.Beta12;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Beta13;

/// <summary>The CLI's Feature page shows remote log entries as "Manager (remote)" (WI-128 TEST-137, TASK-124; R33).</summary>
public sealed class RemoteLogRenderingTests
{
    /// <summary>One log entry exactly as the service's feature detail sends it for input queued on DevCraft Manager.</summary>
    private const string RemoteLogJson = """
        {"id":"7f1c1a0e-5d2b-4c55-9a59-0d8f1b0f3e11","type":"Comment","status":"Implementation","content":"queued on Manager",
         "logDate":"2026-12-05T12:00:00Z","agentProcessId":null,"author":"Manager (remote)","agentId":null,"reviewAgentId":null,"origin":"Manager"}
        """;

    [Fact]
    public void RemoteCommentAndHistoryShowManagerRemote()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };
        var comment = JsonSerializer.Deserialize<FeatureLogView>(RemoteLogJson, options)!;
        var move = comment with { Id = Guid.NewGuid(), Type = LogType.Complete, Content = "Moved from Implementation to Approval by Manager (remote)." };
        var detail = BoardTestData.Detail(BoardTestData.Card("Remote", FeatureStatus.Approval), logs: [BoardTestData.Log(LogType.Comment, "typed here"), comment, move]);

        var text = FeatureDetailView.Render(detail);

        Assert.Equal("Manager", comment.Origin);
        Assert.Contains("Manager (remote) [Implementation]", text);
        Assert.Contains("Manager (remote) [Complete] [Implementation] Moved from Implementation to Approval by Manager (remote).", text);
        Assert.Contains("Operator [Implementation]", text);
    }

    [Fact]
    public void WrappedRemoteTextIsShownPlain()
    {
        var wrapped = BoardTestData.Log(LogType.Comment, DevCraft.Core.Automation.RemoteInstructionText.Wrap("queued on Manager")) with { Origin = "Manager", Author = "Manager (remote)" };
        var detail = BoardTestData.Detail(BoardTestData.Card("Remote", FeatureStatus.Approval), logs: [wrapped]);

        var text = FeatureDetailView.Render(detail);

        Assert.Contains("    queued on Manager", text);
        Assert.DoesNotContain("<<<", text);
    }
}
