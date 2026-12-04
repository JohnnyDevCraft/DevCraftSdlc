namespace DevCraft.Cli.Tests.Beta12.Release;

/// <summary>
/// TEST-067 (R9.1, TASK-096): every endpoint the UI's API client calls has a row in <c>docs/parity-inventory.md</c>
/// with a CLI equivalent and a real test, and every test the inventory names exists in a test assembly.
/// </summary>
public sealed class ParityInventoryTests
{
    /// <summary>
    /// Statuses that answer "what does the CLI do for this UI call". "CLI differs" is parity with a different
    /// interaction (same data and rules); "Unused by the UI" is a client method no screen calls. "CLI adds" alone does
    /// not count, because it describes something the UI does not have.
    /// </summary>
    private static readonly string[] CoveringStatuses = ["Parity", "CLI differs", "Visual only", "Unused by the UI"];

    private static readonly string[] AllStatuses = [.. CoveringStatuses, "CLI adds"];

    [Fact]
    public void EveryUiApiCallHasCliEquivalentAndTest()
    {
        string apiService = File.ReadAllText(Path.Combine(
            SourceTree.Root(), "src", "DevCraft.UI", "src", "app", "core", "api.service.ts"));
        IReadOnlyList<ApiEndpoint> uiCalls = UiApiCallParser.Parse(apiService);
        IReadOnlyList<InventoryRow> rows = ParityInventoryDocument.ParityRows(ParityInventoryDocument.Read());
        TestAssemblyCatalog catalog = TestAssemblyCatalog.Load();

        Assert.True(uiCalls.Count >= 60, $"Parsed only {uiCalls.Count} UI calls; the parser has drifted from api.service.ts.");

        List<string> problems = [];
        foreach (ApiEndpoint call in uiCalls)
        {
            bool covered = rows.Any(row =>
                CoveringStatuses.Contains(row.Status)
                && row.Tests.Count > 0
                && row.CliEquivalent.Length > 0
                && row.Endpoints.Any(e => e.Matches(call)));
            if (!covered)
            {
                problems.Add($"No Parity, CLI differs, Visual only or Unused row with a test for UI call {call}");
            }
        }

        foreach (InventoryRow row in rows)
        {
            if (!AllStatuses.Contains(row.Status))
            {
                problems.Add($"[{row.Section}] '{row.Control}': unknown status '{row.Status}'");
            }

            if (row.Tests.Count == 0)
            {
                problems.Add($"[{row.Section}] '{row.Control}': no test named");
            }

            problems.AddRange(row.Tests
                .Where(test => !catalog.Contains(test))
                .Select(test => $"[{row.Section}] '{row.Control}': test '{test}' does not exist"));
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }
}
