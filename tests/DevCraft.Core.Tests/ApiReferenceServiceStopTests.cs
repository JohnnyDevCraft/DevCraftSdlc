using DevCraft.Core.Automation;

namespace DevCraft.Core.Tests;

/// <summary>TASK-063: the service stop endpoint is listed for agents as an ask-first operation.</summary>
public class ApiReferenceServiceStopTests
{
    [Fact]
    public void ServiceStop_IsAskFirst_AndExplained()
    {
        var text = ApiReferenceWriter.Render("http://127.0.0.1:5517", "/data/api-token", [new("POST", "/api/service/stop")]);

        Assert.Contains("| `POST /api/service/stop` |  | ask first |", text, StringComparison.Ordinal);
        Assert.Contains("stop the DevCraft service", text, StringComparison.Ordinal);
    }
}
