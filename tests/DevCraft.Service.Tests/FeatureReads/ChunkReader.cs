using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace DevCraft.Service.Tests.FeatureReads;

/// <summary>Reads every chunk of an entry or resource over HTTP, checking each response against the budget.</summary>
public static class ChunkReader
{
    public static async Task<(string Text, List<JsonObject> Chunks)> ReadAll(HttpClient client, string path)
    {
        var chunks = new List<JsonObject>();
        var text = new System.Text.StringBuilder();
        var separator = path.Contains('?') ? '&' : '?';
        var next = path;
        while (true)
        {
            var response = await client.GetAsync(next);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var chunk = JsonNode.Parse(await ReadAssert.WithinBudget(response))!.AsObject();
            chunks.Add(chunk);
            text.Append(chunk["content"]!.GetValue<string>());
            if (!chunk["hasMore"]!.GetValue<bool>())
            {
                Assert.Equal(chunk["totalLength"]!.GetValue<int>(), text.Length);
                return (text.ToString(), chunks);
            }

            next = $"{path}{separator}offset={chunk["nextOffset"]!.GetValue<int>()}";
        }
    }
}
