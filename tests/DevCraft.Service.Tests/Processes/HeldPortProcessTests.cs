using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service.Tests.Processes;

/// <summary>A held API port stops the start before the database is touched, without a restart loop (WI-160 R15 to R17).</summary>
[Collection(ServiceProcessCollection.Name)]
public sealed class HeldPortProcessTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private static TcpListener Hold(int port)
    {
        var listener = new TcpListener(IPAddress.Loopback, port);
        listener.Start();
        return listener;
    }

    /// <summary>Marks the database as one schema version older; the next start would back it up and upgrade it.</summary>
    private static void MakeOlder(ServiceProcess service) => service.WithDb(db =>
    {
        db.SchemaInfo.ExecuteUpdate(s => s.SetProperty(i => i.Version, i => i.Version - 1));
        db.Database.ExecuteSqlRaw("PRAGMA wal_checkpoint(TRUNCATE)");
    });

    private static string[] Backups(ServiceProcess service) => Directory.GetFiles(service.DataFolder, "*.pre-v*");

    [Fact]
    public async Task HeldPort_ExitsZero_OneLine_NoDatabase()
    {
        using var service = new ServiceProcess();
        using var holder = Hold(service.Port);

        service.Start();
        Assert.NotNull(await service.WaitForExitAsync(Limit));

        Assert.Equal(0, service.ExitCode);
        var line = Assert.Single(service.Error.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        Assert.Contains($"Port {service.Port} ", line);
        Assert.Contains("devcraft service start", line);
        Assert.False(File.Exists(service.DatabaseFile));
        var entry = Assert.Single(File.ReadAllLines(Assert.Single(Directory.GetFiles(Path.Combine(service.DataFolder, "logs"), "*.jsonl"))));
        Assert.Contains($"Port {service.Port} ", entry);
        Assert.Contains("\"level\":\"Error\"", entry);
    }

    [Fact]
    public async Task HeldPort_OldSchema_NoBackupNoUpgrade()
    {
        using var service = new ServiceProcess();
        MakeOlder(service);
        var before = SHA256.HashData(File.ReadAllBytes(service.DatabaseFile));
        using var holder = Hold(service.Port);

        service.Start();
        Assert.NotNull(await service.WaitForExitAsync(Limit));

        Assert.Empty(Backups(service));
        Assert.Equal(before, SHA256.HashData(File.ReadAllBytes(service.DatabaseFile)));
        Assert.Equal(0, service.ExitCode);
    }

    [Fact]
    public async Task RestartRightAfterStop_WithClient_Starts()
    {
        using var service = new ServiceProcess();
        await service.StartHealthyAsync();
        using var client = service.Client();
        using var response = await client.GetAsync("/api/events", HttpCompletionOption.ResponseHeadersRead);
        await service.RequestStopAsync();
        Assert.NotNull(await service.WaitForExitAsync(Limit));

        await service.StartHealthyAsync();

        Assert.False(service.HasExited);
    }

    [Fact]
    public async Task DatabaseUpgradeFailure_StillExitsOne()
    {
        using var service = new ServiceProcess();
        service.WithDb(db =>
        {
            db.SchemaInfo.ExecuteUpdate(s => s.SetProperty(i => i.Version, i => i.Version - 1));
            db.Database.ExecuteSqlRaw("DROP TABLE ManagerSyncRecords");
        });

        service.Start();
        Assert.NotNull(await service.WaitForExitAsync(Limit));

        Assert.Equal(1, service.ExitCode);
    }
}
