namespace DevCraft.Core.FeatureReads;

/// <summary>
/// The <c>author</c> filter values of the log index, with the precedence <c>ManagerSyncMapper.AuthorType</c> uses:
/// Manager origin, then step agent, then review agent; anything else was the operator (or DevCraft itself).
/// </summary>
public static class LogAuthorFilter
{
    public const string Operator = "operator";
    public const string Agent = "agent";
    public const string Review = "review";
    public const string Manager = "manager";

    public static readonly IReadOnlyList<string> All = [Operator, Agent, Review, Manager];
}
