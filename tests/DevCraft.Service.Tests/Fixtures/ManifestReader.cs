using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using DevCraft.Core.Automation;
using DevCraft.Core.Retrieval;

namespace DevCraft.Service.Tests.Fixtures;

/// <summary>Reads a manifest the way an agent must: every collection page and every resource in full, checking the budget.</summary>
public sealed class ManifestReader(HttpClient client)
{
    public async Task<JsonObject> GetAsync(string url, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var response = await client.GetAsync(url);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"{url}: {(int)response.StatusCode} {text[..Math.Min(text.Length, 500)]}");
        if (expected == HttpStatusCode.OK)
        {
            Assert.True(ResponseBudget.Fits(text), $"{url} is {ResponseBudget.McpSize(text)} bytes inside MCP");
        }

        return JsonNode.Parse(text)!.AsObject();
    }

    /// <summary>Every reference of one collection, following its next links.</summary>
    public async Task<List<JsonObject>> CollectionAsync(JsonObject manifest, string name)
    {
        var collection = manifest["collections"]!.AsArray().Single(c => c!["name"]!.GetValue<string>() == name)!;
        var items = collection["items"]!.AsArray().Select(i => i!.AsObject()).ToList();
        var next = collection["next"]?.GetValue<string>();
        while (next is not null)
        {
            var page = await GetAsync(next);
            items.AddRange(page["items"]!.AsArray().Select(i => i!.AsObject()));
            next = page["next"]?.GetValue<string>();
        }

        Assert.Equal(collection["total"]!.GetValue<int>(), items.Count);
        return items;
    }

    /// <summary>The full text behind a reference URL, joining chunks (unwrapping Manager markers per chunk when asked).</summary>
    public async Task<string> TextAsync(string url, bool unwrap = false)
    {
        var builder = new StringBuilder();
        string? next = url;
        var guard = 0;
        while (next is not null)
        {
            Assert.True(++guard < 1_000);
            var chunk = await GetAsync(next);
            var text = chunk["text"]!.GetValue<string>();
            builder.Append(unwrap ? RemoteInstructionText.Unwrap(text) : text);
            next = chunk["complete"]!.GetValue<bool>() ? null : chunk["next"]!.GetValue<string>();
        }

        return builder.ToString();
    }

    /// <summary>The value of a manifest text field: inline, or the text behind its reference.</summary>
    public async Task<string?> FieldAsync(JsonNode field) =>
        field["reference"] is { } reference ? await TextAsync(reference["url"]!.GetValue<string>()) : field["value"]?.GetValue<string>();
}
