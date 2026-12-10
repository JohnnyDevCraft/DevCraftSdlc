using System.Text.Json;

namespace DevCraft.Core.Configuration;

/// <summary>Which saved settings need a service restart (WI-140 R9.1): every change does, except the Announce toggle, which applies live.</summary>
public static class AppConfigChanges
{
    public static bool RestartRequired(AppConfig before, AppConfig after)
    {
        var liveBefore = before.Announce;
        var liveAfter = after.Announce;
        try
        {
            before.Announce = after.Announce = new AnnounceSettings();
            return JsonSerializer.Serialize(before) != JsonSerializer.Serialize(after);
        }
        finally
        {
            before.Announce = liveBefore;
            after.Announce = liveAfter;
        }
    }
}
