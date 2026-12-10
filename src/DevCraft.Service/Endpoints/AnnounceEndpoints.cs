using DevCraft.Core.Speech;

namespace DevCraft.Service.Endpoints;

/// <summary>DevCraft Announce status and Test Announcement (WI-140 R9.2). No operator approval is needed for either.</summary>
public static class AnnounceEndpoints
{
    public static void Map(WebApplication app)
    {
        var group = app.MapGroup("/api/announce");
        group.MapGet("/status", (SpeechQueue queue, ServiceEnvironment env) => Results.Ok(AnnounceStatus.Read(queue, env.Config.Announce.Enabled)));
        group.MapPost("/test", (SpeechQueue queue, ServiceEnvironment env) =>
            AnnounceStatus.Test(queue, env.Config.Announce.Enabled, out var status)
                ? Results.Accepted(value: status)
                : Results.Conflict(new { error = status.Reason ?? "Speech is not available.", guidance = status.Guidance, status }));
    }
}
