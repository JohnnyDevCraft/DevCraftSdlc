using DevCraft.Cli.Situation;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Beta12.Situation;

public sealed class LogEntryFormTests
{
    [Theory]
    [InlineData("Task, Project")]
    [InlineData("2")]
    public void RejectsContextThatIsNotOneName(string context)
    {
        var entry = new SALogEntry();
        var values = new Dictionary<string, string> { [LogEntryForm.Date] = "", [LogEntryForm.ContextType] = context, [LogEntryForm.Contents] = "x" };

        string? error = LogEntryForm.Apply(values, entry, DateTime.UtcNow);

        Assert.StartsWith("Context must be one of", error);
    }
}
