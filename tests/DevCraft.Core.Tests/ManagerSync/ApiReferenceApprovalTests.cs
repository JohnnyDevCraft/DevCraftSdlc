using DevCraft.Core.Automation;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>
/// TEST-056 (R9): agents must ask the operator before any Manager action that changes something (connect, disconnect,
/// URL change, directive opt-in, sync). Reading Manager settings and status stays free, as for every other resource.
/// </summary>
public class ApiReferenceApprovalTests
{
    private static readonly ApiEndpointInfo[] ManagerEndpoints =
    [
        new("POST", "/api/manager/connect"),
        new("POST", "/api/manager/disconnect"),
        new("PUT", "/api/manager/settings"),
        new("POST", "/api/manager/sync"),
        new("POST", "/api/manager/reconcile"),
        new("DELETE", "/api/manager/connection"),
        new("POST", "/api/manager/held/retry"),
        new("POST", "/api/manager/resend"),
        new("GET", "/api/manager/resend-candidates"),
        new("GET", "/api/manager/settings"),
        new("GET", "/api/manager/status"),
        new("GET", "/api/manager/held"),
        new("GET", "/api/manager/completeness"),
    ];

    [Fact]
    public void ManagerRoutesAskFirst()
    {
        var text = ApiReferenceWriter.Render("http://127.0.0.1:5517", "/data/api-token", ManagerEndpoints);

        foreach (var endpoint in ManagerEndpoints.Where(e => e.Method != "GET" || e.Route == "/api/manager/resend-candidates"))
        {
            Assert.Contains($"| `{endpoint.Method} {endpoint.Route}` |  | ask first |", text, StringComparison.Ordinal);
        }

        Assert.Contains("| `GET /api/manager/status` |  |  |", text, StringComparison.Ordinal);
        Assert.Contains("| `GET /api/manager/held` |  |  |", text, StringComparison.Ordinal);
        Assert.Contains("| `GET /api/manager/completeness` |  |  |", text, StringComparison.Ordinal);
        Assert.Contains("`/api/manager`", text, StringComparison.Ordinal);
    }
}
