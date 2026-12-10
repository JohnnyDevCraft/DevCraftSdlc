using DevCraft.Core.Speech;

namespace DevCraft.Service.Announce;

/// <summary>
/// Runs the one playback owner (WI-140 R8.1): probes at start, applies the saved setting, plays the queue, and cancels the
/// current utterance when the service stops.
/// </summary>
public sealed class SpeechQueueHostedService(SpeechQueue queue, ServiceEnvironment environment) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        queue.Probe();
        queue.SetEnabled(environment.Config.Announce.Enabled);
        return queue.RunAsync(stoppingToken);
    }
}
