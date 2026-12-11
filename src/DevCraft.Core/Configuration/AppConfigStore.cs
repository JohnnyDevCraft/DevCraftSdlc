using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace DevCraft.Core.Configuration;

public static class AppConfigStore
{
    public const string FileName = "AppConfig.json";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>The default location: beside the running binary.</summary>
    public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, FileName);

    public static AppConfig Load(string path)
    {
        if (!File.Exists(path))
        {
            return new AppConfig();
        }

        return Normalize(JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(path), Options) ?? new AppConfig());
    }

    /// <summary>Repairs values that have a fixed set of options, such as the situation scale (R9).</summary>
    public static AppConfig Normalize(AppConfig config)
    {
        config.Situation ??= new SituationSettings();
        config.Situation.Scale = SituationSettings.NormalizeScale(config.Situation.Scale);
        config.Situation.SummaryAgent ??= new BuiltInAgentSettings();
        config.Logging ??= new LoggingSettings();
        config.Terminal ??= new TerminalSettings();
        config.Assist ??= new AssistSettings();
        config.Assist.LastAgent ??= new BuiltInAgentSettings();
        config.Announce ??= new AnnounceSettings();
        config.Editor ??= new EditorSettings();
        config.Editor.VsCode ??= new VsCodeSelection();
        return config;
    }

    public static void Save(string path, AppConfig config)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(Normalize(config), Options));
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>
    /// Keeps every value already in the file and adds settings that are new in this version with their defaults
    /// (RT-8, CL-031). The existing file is backed up first. Unknown keys are kept.
    /// </summary>
    public static void Merge(string path)
    {
        var defaults = JsonSerializer.SerializeToNode(new AppConfig(), Options)!.AsObject();
        if (!File.Exists(path))
        {
            Save(path, new AppConfig());
            return;
        }

        var original = File.ReadAllText(path);
        var existing = JsonNode.Parse(original) as JsonObject ?? new JsonObject();
        if (!AddMissing(existing, defaults))
        {
            return;
        }

        File.WriteAllText($"{path}.{DateTime.UtcNow:yyyyMMddTHHmmssfffZ}.bak", original);
        var temp = path + ".tmp";
        File.WriteAllText(temp, existing.ToJsonString(Options));
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>Adds keys missing from <paramref name="target"/>; returns true when anything was added.</summary>
    private static bool AddMissing(JsonObject target, JsonObject defaults)
    {
        var changed = false;
        foreach (var (key, value) in defaults)
        {
            var match = target.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase));
            if (match.Key is null)
            {
                target[key] = value?.DeepClone();
                changed = true;
            }
            else if (match.Value is JsonObject childTarget && value is JsonObject childDefaults)
            {
                changed |= AddMissing(childTarget, childDefaults);
            }
        }

        return changed;
    }
}
