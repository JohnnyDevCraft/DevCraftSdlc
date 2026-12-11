using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DevCraft.Cli.Settings;

/// <summary>Reads and writes one dotted path of the settings JSON, and converts a setting to and from form text.</summary>
public static class SettingsJson
{
    public static JsonNode? Get(JsonObject settings, string path)
    {
        JsonNode? node = settings;
        foreach (string part in path.Split('.'))
        {
            node = node is JsonObject obj && obj.TryGetPropertyValue(part, out JsonNode? child) ? child : null;
        }

        return node;
    }

    /// <summary>Sets one path, creating missing parent objects; every other key is left as it is.</summary>
    public static void Set(JsonObject settings, string path, JsonNode? value)
    {
        string[] parts = path.Split('.');
        JsonObject parent = settings;
        foreach (string part in parts[..^1])
        {
            if (parent[part] is not JsonObject child)
            {
                child = new JsonObject();
                parent[part] = child;
            }

            parent = child;
        }

        parent[parts[^1]] = value;
    }

    /// <summary>The text the form shows for a setting (connection string passwords masked).</summary>
    public static string Display(SettingsField field, JsonNode? node) => field.Kind switch
    {
        SettingsFieldKind.List => node is JsonArray list ? string.Join(", ", list.Select(Text)) : "",
        SettingsFieldKind.Map => node is JsonObject map ? string.Join("; ", map.Select(p => $"{p.Key}={Text(p.Value)}")) : "",
        SettingsFieldKind.YesNo => node is JsonValue value && value.TryGetValue(out bool flag) ? (flag ? "yes" : "no") : "",
        SettingsFieldKind.ConnectionString => ConnectionStringMask.Apply(Text(node)),
        _ => Text(node),
    };

    /// <summary>Reads form text back into JSON; returns an error message when the text is not valid for the field.</summary>
    public static string? TryParse(SettingsField field, string text, out JsonNode? value)
    {
        string trimmed = text.Trim();
        value = null;
        switch (field.Kind)
        {
            case SettingsFieldKind.Integer:
                if (!int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number)
                    || number < field.Minimum || number > field.Maximum)
                {
                    return $"{SettingsRestart.Name(field)} must be a whole number{Range(field)}.";
                }

                value = JsonValue.Create(number);
                return null;
            case SettingsFieldKind.List:
                value = new JsonArray([.. trimmed.Split(',').Select(s => s.Trim()).Where(s => s.Length > 0).Select(s => (JsonNode?)JsonValue.Create(s))]);
                return null;
            case SettingsFieldKind.Map:
                JsonObject map = [];
                foreach (string pair in trimmed.Split(';').Select(p => p.Trim()).Where(p => p.Length > 0))
                {
                    int at = pair.IndexOf('=');
                    if (at <= 0)
                    {
                        return $"{SettingsRestart.Name(field)}: '{pair}' is not key=value.";
                    }

                    map[pair[..at].Trim()] = pair[(at + 1)..].Trim();
                }

                value = map;
                return null;
            case SettingsFieldKind.Choice:
                string? choice = field.Choices?.FirstOrDefault(c => string.Equals(c, trimmed, StringComparison.OrdinalIgnoreCase));
                if (choice is null)
                {
                    return $"{SettingsRestart.Name(field)} must be one of: {string.Join(", ", (field.Choices ?? []).Select(c => c.Length == 0 ? "(empty)" : c))}.";
                }

                value = JsonValue.Create(choice);
                return null;
            case SettingsFieldKind.YesNo:
                bool? flag = trimmed.ToLowerInvariant() switch
                {
                    "yes" or "y" or "true" => true,
                    "no" or "n" or "false" => false,
                    _ => null,
                };
                if (flag is null)
                {
                    return $"{SettingsRestart.Name(field)} must be yes or no.";
                }

                value = JsonValue.Create(flag.Value);
                return null;
            default:
                value = JsonValue.Create(trimmed);
                return null;
        }
    }

    private static string Range(SettingsField field) => (field.Minimum, field.Maximum) switch
    {
        (int.MinValue, int.MaxValue) => "",
        (_, int.MaxValue) => $" of at least {field.Minimum}",
        _ => $" from {field.Minimum} to {field.Maximum}",
    };

    private static string Text(JsonNode? node) => node switch
    {
        null => "",
        JsonValue value when value.GetValueKind() == JsonValueKind.String => value.GetValue<string>(),
        _ => node.ToJsonString(),
    };
}
