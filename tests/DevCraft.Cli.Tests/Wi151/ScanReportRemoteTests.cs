using System.Text.Json.Nodes;
using DevCraft.Cli.RepoGroups;

namespace DevCraft.Cli.Tests.Wi151;

/// <summary>The CLI rescan output shows remote updates and conflicts in words (WI-151 R7, TEST-028).</summary>
public sealed class ScanReportRemoteTests
{
    [Fact]
    public void CliRescanShowsRemoteUpdatesAndConflicts()
    {
        var report = JsonNode.Parse("""
            {
              "path": "/src", "added": 0, "linked": 0, "projectsCreated": 0, "localOnly": 0, "existing": 2,
              "missing": [], "skipped": [], "notes": [],
              "remoteUpdates": [ { "project": "ShipSimV2", "kind": "Fill", "oldValue": "(blank)", "newValue": "https://github.com/acme/ShipSimV2.git", "note": "ShipSimV2: remote filled with https://github.com/acme/ShipSimV2.git." } ],
              "remoteConflicts": [ { "project": "Api", "kind": "Conflict", "oldValue": "https://github.com/acme/api.git", "newValue": "https://github.com/acme/api.git", "note": "Api: its working copy reports https://***@github.com/acme/other.git, a different repository." } ]
            }
            """)!.AsObject();

        var lines = ScanReportWriter.Lines(report);

        Assert.Contains("Remote updated: ShipSimV2: remote filled with https://github.com/acme/ShipSimV2.git.", lines);
        Assert.Contains("Remote conflict: Api: its working copy reports https://***@github.com/acme/other.git, a different repository.", lines);
        Assert.DoesNotContain(lines, l => l.Contains("{", StringComparison.Ordinal));
    }

    [Fact]
    public void EmptyReportShowsNoRemoteLines()
    {
        var report = JsonNode.Parse("""{ "path": "/src", "remoteUpdates": [], "remoteConflicts": [] }""")!.AsObject();

        Assert.DoesNotContain(ScanReportWriter.Lines(report), l => l.StartsWith("Remote", StringComparison.Ordinal));
    }
}
