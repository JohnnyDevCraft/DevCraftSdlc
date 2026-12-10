using DevCraft.Core.Announce;
using DevCraft.Core.Data;
using DevCraft.Core.Logging;
using DevCraft.Core.Speech;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service.Announce;

/// <summary>Registers the announcer and the speech queue (WI-140 Phases 5 and 6).</summary>
public static class AnnounceServices
{
    public const string EventKind = "announce";

    public static IServiceCollection AddAnnounce(this IServiceCollection services, ServiceEnvironment environment)
    {
        services.AddSingleton<ISpeechProcess, ProcessSpeechProcess>();
        services.AddSingleton(sp => SpeechBackendFactory.ForCurrentPlatform(sp.GetRequiredService<ISpeechProcess>()));
        services.AddSingleton(sp =>
        {
            var queue = new SpeechQueue(sp.GetRequiredService<ISpeechBackend>(), sp.GetRequiredService<IServiceActivityLog>());
            var events = sp.GetRequiredService<EventHub>();
            queue.Availability.Changed += _ => events.Publish(EventKind);
            return queue;
        });
        services.AddSingleton<IUtteranceQueue>(sp => sp.GetRequiredService<SpeechQueue>());
        services.AddSingleton(sp => new Announcer(
            sp.GetRequiredService<IDbContextFactory<DevCraftDbContext>>(),
            new AnnouncementCoalescer(TimeProvider.System),
            () => new AnnouncerSettings(
                environment.Config.Announce.Enabled,
                Math.Max(1, environment.Config.Automation.MaxConcurrentAgents),
                Math.Max(0, environment.Config.Automation.MaxBlockResolutionAttempts)),
            sp.GetRequiredService<IUtteranceQueue>(),
            sp.GetRequiredService<IServiceActivityLog>()));
        services.AddHostedService<SpeechQueueHostedService>();
        services.AddHostedService<AnnouncerHostedService>();
        return services;
    }
}
