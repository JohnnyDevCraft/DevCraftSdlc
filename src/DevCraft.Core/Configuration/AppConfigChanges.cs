using System.Text.Json;
using System.Text.Json.Nodes;

namespace DevCraft.Core.Configuration;

/// <summary>Which saved settings need a service restart (WI-140 R9.1): every change does, except the Announce toggle, which applies live.</summary>
public static class AppConfigChanges
{
    public static bool RestartRequired(AppConfig before, AppConfig after) => !JsonNode.DeepEquals(WithoutLive(before), WithoutLive(after));

    /// <summary>The config as JSON without the live-applied section; the config objects themselves are never changed.</summary>
    private static JsonObject WithoutLive(AppConfig config)
    {
        var node = JsonSerializer.SerializeToNode(config)!.AsObject();
        node.Remove(nameof(AppConfig.Announce));
        return node;
    }
}
