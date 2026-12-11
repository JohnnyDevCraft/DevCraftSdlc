using System.Text.Json.Nodes;
using DevCraft.Cli.Board;
using DevCraft.Cli.Tests.Beta12;
using DevCraft.Cli.Tests.Beta12.Release;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Rc1;

/// <summary>
/// TEST-062 (WI-143 R3.5, D4): the CLI offers the same actions, in the same order, as the UI for every state in the
/// shared fixture <c>tests/fixtures/feature-action-eligibility.json</c> that <c>feature-actions.service.spec.ts</c> reads.
/// </summary>
public sealed class FeatureActionEligibilityParityTests
{
    private static readonly Dictionary<string, FeatureAction> UiIds = new()
    {
        ["run"] = FeatureAction.Run,
        ["unblock"] = FeatureAction.Unblock,
        ["complete"] = FeatureAction.Complete,
        ["return"] = FeatureAction.Return,
        ["merge-locally"] = FeatureAction.MergeLocally,
        ["move-approval"] = FeatureAction.MoveToApproval,
        ["move-complete"] = FeatureAction.MoveToComplete,
        ["cancel"] = FeatureAction.Cancel,
        ["release"] = FeatureAction.Release,
        ["open-vscode"] = FeatureAction.OpenInVsCode,
        ["open-terminal"] = FeatureAction.OpenInTerminal,
    };

    private static JsonArray Rows() =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(SourceTree.Root(), "tests", "fixtures", "feature-action-eligibility.json")))!["rows"]!.AsArray();

    public static TheoryData<string> Names()
    {
        TheoryData<string> names = [];
        foreach (JsonNode? row in Rows())
        {
            names.Add(row!["name"]!.GetValue<string>());
        }

        return names;
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void CliMatchesSharedFixture(string name)
    {
        JsonNode row = Rows().Single(r => r!["name"]!.GetValue<string>() == name)!;
        JsonNode state = row["card"]!;
        var card = BoardTestData.Card(
            name,
            Enum.Parse<FeatureStatus>(state["status"]!.GetValue<string>()),
            isActive: state["isActive"]!.GetValue<bool>(),
            waitingForOperator: state["waitingForOperator"]!.GetValue<bool>(),
            workingCopy: state["workingCopy"]!.GetValue<bool>() ? "/repos/g1/api" : null) with
        {
            CanMergeLocally = state["canMergeLocally"]!.GetValue<bool>(),
        };

        var expected = row["actions"]!.AsArray().Select(a => UiIds[a!.GetValue<string>()]).ToList();

        Assert.Equal(expected, FeatureActionEligibility.Available(card));
    }
}
