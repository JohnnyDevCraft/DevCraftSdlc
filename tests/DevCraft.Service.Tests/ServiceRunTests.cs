using DevCraft.Core.Logging;
using Microsoft.AspNetCore.Connections;
using Microsoft.Extensions.Logging;

namespace DevCraft.Service.Tests;

/// <summary>A port taken between the check and the bind gives the same message and exit code (WI-160 TASK-014).</summary>
public sealed class ServiceRunTests
{
    private sealed class RecordingLog : IServiceActivityLog
    {
        public List<ServiceLogEntry> Entries { get; } = [];

        public DateTime Now => DateTime.UtcNow;

        public void Write(ServiceLogEntry entry) => Entries.Add(entry);

        public ActivityScope Begin(string category, string action, string message, IReadOnlyDictionary<string, string>? relatedIds = null) =>
            ActivityScopes.Create(this, category, action, message, relatedIds);
    }

    private readonly StringWriter _error = new();
    private readonly RecordingLog _log = new();

    private int Run(Action run) => ServiceRun.Run(run, new PortHeldReport(5599, _error, _log));

    [Fact]
    public void AddressInUse_ReportsOnce_AndReturnsZero()
    {
        var code = Run(() => throw new IOException("Failed to bind", new AddressInUseException("in use")));

        Assert.Equal(0, code);
        Assert.Equal(
            "Port 5599 is already in use by another program, so the DevCraft service did not start and will stay stopped. Free the port, then run: devcraft service start",
            _error.ToString().Trim());
        var entry = Assert.Single(_log.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Contains("5599", entry.Message);
    }

    [Fact]
    public void AnotherIOException_IsRethrown()
    {
        var failure = new IOException("disk full");

        Assert.Same(failure, Assert.Throws<IOException>(() => Run(() => throw failure)));
        Assert.Empty(_log.Entries);
    }

    [Fact]
    public void NormalEnd_ReturnsZeroWithoutAReport()
    {
        Assert.Equal(0, Run(() => { }));
        Assert.Empty(_error.ToString());
    }
}
