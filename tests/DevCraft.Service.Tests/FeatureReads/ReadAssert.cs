using System.Net;
using DevCraft.Core.FeatureReads;

namespace DevCraft.Service.Tests.FeatureReads;

/// <summary>Assertions shared by the bounded read tests.</summary>
public static class ReadAssert
{
    /// <summary>The response's MCP tool text is within <see cref="ResponseBudget.MaxToolTextBytes"/>.</summary>
    public static async Task<string> WithinBudget(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        var bytes = ResponseBudget.ToolTextBytes((int)response.StatusCode, response.ReasonPhrase, body);
        Assert.True(bytes <= ResponseBudget.MaxToolTextBytes, $"Tool text is {bytes} bytes.");
        return body;
    }

    public static async Task<string> Error(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        return System.Text.Json.Nodes.JsonNode.Parse(body)!["error"]!.GetValue<string>();
    }
}
