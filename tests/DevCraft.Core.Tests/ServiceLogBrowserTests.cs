using DevCraft.Core.Automation;

namespace DevCraft.Core.Tests;

/// <summary>Beta 12 TEST-063 (Core part): the API reference lists only the service log parameters the endpoint reads.</summary>
public class ServiceLogBrowserTests
{
    [Fact]
    public void ApiReferenceHasNoCategoryParam()
    {
        var text = ApiReferenceWriter.Render("http://127.0.0.1:5517", "/data/api-token", [new("GET", "/api/service-log")]);
        var row = text.Split('\n').Single(line => line.StartsWith("| `GET /api/service-log`", StringComparison.Ordinal));

        Assert.DoesNotContain("category=", row);
        foreach (var parameter in new[] { "date=", "level=", "contains=", "sort=", "desc=", "page=", "pageSize=" })
        {
            Assert.Contains(parameter, row);
        }
    }
}
