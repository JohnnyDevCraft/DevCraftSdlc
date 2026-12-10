using DevCraft.Core.Announce;

namespace DevCraft.Service.Announce;

/// <summary>Feeds published facts to the announcer until the service stops (WI-140 TASK-053).</summary>
public sealed class AnnouncerHostedService(Announcer announcer, AnnouncementPublisher publisher) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => announcer.RunAsync(publisher.Reader, stoppingToken);
}
