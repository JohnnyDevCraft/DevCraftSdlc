namespace DevCraft.Core.ManagerSync;

/// <summary>The <c>author_type</c> values sent on Feature log entries (Research T7, D9). They fit Manager's 32 characters.</summary>
public static class ManagerAuthorTypes
{
    public const string Operator = "Operator";
    public const string Agent = "Agent";
    public const string ReviewAgent = "ReviewAgent";
    public const string Manager = "Manager";
}
