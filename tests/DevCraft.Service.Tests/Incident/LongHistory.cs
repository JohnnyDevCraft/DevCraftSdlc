using DevCraft.Service.Tests.FeatureReads;

namespace DevCraft.Service.Tests.Incident;

/// <summary>
/// Long Feature histories written through the production writers (WI-8 TASK-902): implementation → review → return
/// cycles whose review and return bodies are padded to reach a target size.
/// </summary>
public sealed record LongHistory(HandoffScenario Scenario, List<(Guid Code, Guid Security, Guid Return)> Cycles, Guid RunId)
{
    /// <summary>Text with quotes, newlines, a surrogate pair and markup, so JSON escaping costs show up.</summary>
    public static string Padding(int length, int cycle)
    {
        var unit = $"\nCycle {cycle}: \"finding\" at src/File.cs:42 <b>fix</b> & retest 😀;";
        return string.Concat(Enumerable.Repeat(unit, length / unit.Length + 1))[..length].TrimEnd('\uD83D');
    }

    /// <summary><paramref name="cycles"/> full cycles, each body padded to <paramref name="padding"/> units, then the next implementation run.</summary>
    public static LongHistory Create(ServiceFactory factory, int cycles, int padding)
    {
        var scenario = HandoffScenario.Create(factory);
        var list = new List<(Guid, Guid, Guid)>();
        for (var i = 1; i <= cycles; i++)
        {
            list.Add(scenario.Cycle(Padding(padding, i)));
        }

        return new LongHistory(scenario, list, scenario.StartRun());
    }

    /// <summary>
    /// The incident (R12.1): more than 234k characters of older history, then a code review, a security review and the
    /// operator's return, then the returned implementation run.
    /// </summary>
    public static LongHistory Incident(ServiceFactory factory)
    {
        var scenario = HandoffScenario.Create(factory);
        var list = new List<(Guid, Guid, Guid)>();
        for (var i = 1; i <= 3; i++)
        {
            list.Add(scenario.Cycle(Padding(30_000, i)));
        }

        list.Add(scenario.Cycle(Padding(4_000, 4)));
        return new LongHistory(scenario, list, scenario.StartRun());
    }

    public Guid FeatureId => Scenario.FeatureId;

    public (Guid Code, Guid Security, Guid Return) Last => Cycles[^1];

    public string Content(Guid logId) => Scenario.Db(db => db.FeatureLogs.Single(l => l.Id == logId).Content!);
}
