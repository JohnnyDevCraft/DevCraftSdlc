using DevCraft.Core.Automation;
using DevCraft.Core.Configuration;
using DevCraft.Core.Logging;
using Microsoft.Extensions.Logging;

namespace DevCraft.Core.Tests;

public class TickLoggingTests
{
    [Fact]
    public void IdleTick_IsTrace_AndNotWrittenAtDefaultLevel()
    {
        using var directory = new TestDirectory();
        var report = new TickReport();
        var writer = new ServiceLogWriter(directory.Path, () => new LoggingSettings());

        Assert.Equal(LogLevel.Trace, report.LogLevel);
        writer.Log(report.LogLevel, "Automation", "tick", report.Summary());

        Assert.Empty(Directory.GetFiles(directory.Path));
    }

    [Fact]
    public void TickStartingRun_IsInformation()
    {
        var report = new TickReport();
        report.Started.Add(Guid.NewGuid());

        Assert.Equal(LogLevel.Information, report.LogLevel);
        Assert.Contains("started 1", report.Summary());
    }

    [Fact]
    public void TickWithErrors_IsWarning_AndListsErrors()
    {
        var report = new TickReport();
        report.Started.Add(Guid.NewGuid());
        report.Errors.Add("The built-in agent system 'X' is not an active agent system.");

        Assert.Equal(LogLevel.Warning, report.LogLevel);
        Assert.Contains("'X'", report.Summary());
    }
}
