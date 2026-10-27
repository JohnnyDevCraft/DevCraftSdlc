using System.Text.Json;

namespace DevCraft.Cli;

public static class UpgradeAgentResponseParser
{
    // Returns null when the response holds no JSON object.
    public static UpgradeAgentResponse? Parse(string response)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(JsonPayloadExtractor.Extract(response));
            JsonElement root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            bool success = root.TryGetProperty("success", out JsonElement successElement) &&
                successElement.ValueKind == JsonValueKind.True;
            List<LegacyFeatureDescription> features = [];

            if (root.TryGetProperty("features", out JsonElement featuresElement) && featuresElement.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement feature in featuresElement.EnumerateArray())
                {
                    if (feature.ValueKind == JsonValueKind.Object && Text(feature, "legacyFolder") is string folder)
                    {
                        features.Add(new LegacyFeatureDescription(
                            folder,
                            Text(feature, "name"),
                            Text(feature, "shortDescription"),
                            Text(feature, "status"),
                            Text(feature, "workItemId"),
                            Text(feature, "externalReference")));
                    }
                }
            }

            return new UpgradeAgentResponse(success, Text(root, "summary") ?? string.Empty, features);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Text(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out JsonElement value))
        {
            return null;
        }

        string? text = value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null,
        };

        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }
}
