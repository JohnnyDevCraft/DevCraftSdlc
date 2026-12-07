using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace DevCraft.Service.Tests;

/// <summary>
/// Compares API JSON with a fixture under <c>Snapshots/</c>: pretty-printed in the original property order, ids numbered by
/// first appearance and timestamps blanked. Set <c>DEVCRAFT_RECORD_SNAPSHOTS=1</c> to write a missing fixture.
/// </summary>
public static partial class JsonSnapshot
{
    public static void AssertMatches(string name, string json, [CallerFilePath] string source = "")
    {
        var normalized = Normalize(json);
        var path = Path.Combine(FixtureFolder(source), name + ".json");
        if (!File.Exists(path) && Environment.GetEnvironmentVariable("DEVCRAFT_RECORD_SNAPSHOTS") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, normalized);
        }

        Assert.True(File.Exists(path), $"Snapshot fixture {path} is missing.");
        Assert.Equal(File.ReadAllText(path).ReplaceLineEndings("\n"), normalized);
    }

    /// <summary>The test project's <c>Snapshots</c> folder, wherever the calling test file sits.</summary>
    private static string FixtureFolder(string source)
    {
        var folder = Path.GetDirectoryName(source)!;
        while (!File.Exists(Path.Combine(folder, "DevCraft.Service.Tests.csproj")))
        {
            folder = Path.GetDirectoryName(folder)!;
        }

        return Path.Combine(folder, "Snapshots");
    }

    public static string Normalize(string json)
    {
        var node = JsonNode.Parse(json);
        var pretty = node!.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        var ids = new Dictionary<string, string>();
        pretty = GuidPattern().Replace(pretty, m =>
        {
            if (!ids.TryGetValue(m.Value, out var label))
            {
                label = $"<id{ids.Count + 1}>";
                ids[m.Value] = label;
            }

            return label;
        });
        pretty = TimestampPattern().Replace(pretty, "\"<time>\"");
        return pretty.ReplaceLineEndings("\n") + "\n";
    }

    [GeneratedRegex("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")]
    private static partial Regex GuidPattern();

    [GeneratedRegex("\"\\d{4}-\\d{2}-\\d{2}T[0-9:.]+Z?\"")]
    private static partial Regex TimestampPattern();
}
