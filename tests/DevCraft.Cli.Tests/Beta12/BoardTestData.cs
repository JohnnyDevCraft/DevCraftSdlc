using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>Board cards, columns and feature details for the Package 2 tests.</summary>
internal static class BoardTestData
{
    public static readonly CardProject Alpha = new(Guid.Parse("11111111-1111-1111-1111-111111111111"), "Alpha");
    public static readonly CardProject Beta = new(Guid.Parse("22222222-2222-2222-2222-222222222222"), "Beta");

    public static FeatureCard Card(
        string name = "Feature",
        FeatureStatus status = FeatureStatus.Implementation,
        CardProject? project = null,
        CardWorkItem? workItem = null,
        bool isActive = false,
        bool runRequested = false,
        bool waitingForOperator = false,
        bool waitingForCopy = false,
        bool noAgent = false,
        bool waitingForSlot = false,
        string? workingCopy = null,
        string? branch = null,
        string? pullRequestUrl = null,
        Guid? id = null) =>
        new(
            id ?? Guid.NewGuid(),
            name,
            status,
            branch,
            isActive,
            runRequested,
            pullRequestUrl,
            null,
            null,
            null,
            project ?? Alpha,
            workItem ?? WorkItem(1, "Work item one"),
            workingCopy,
            null,
            waitingForOperator,
            waitingForCopy,
            noAgent,
            waitingForSlot);

    public static CardWorkItem WorkItem(int number, string name, Guid? id = null) =>
        new(id ?? Guid.NewGuid(), number, name, AutomationLevel.None, $"WI-{number}", null);

    public static BoardResponse Board(IEnumerable<FeatureCard> cards, params string[] loopErrors) =>
        new(
            cards.GroupBy(c => c.Status).Select(g => new BoardColumn(g.Key, g.ToList())).ToList(),
            new BoardReport(DateTime.UtcNow, [], loopErrors));

    public static FeatureDetailResponse Detail(FeatureCard card, IReadOnlyList<FeatureDocView>? docs = null,
        IReadOnlyList<FeatureLogView>? logs = null, IReadOnlyList<AgentRun>? runs = null, string? description = "The description") =>
        new(card, false, description, docs ?? [], logs ?? [], runs ?? []);

    public static FeatureLogView Log(LogType type, string content, string author = "Operator") =>
        new(Guid.NewGuid(), type, FeatureStatus.Implementation, content, DateTime.UtcNow, null, author, null, null);
}
