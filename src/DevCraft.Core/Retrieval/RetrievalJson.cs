using System.Text.Json;
using System.Text.Json.Serialization;

namespace DevCraft.Core.Retrieval;

/// <summary>
/// The serializer options retrieval responses are written and measured with. They match the service's own JSON
/// options (web defaults, enums as strings), so a body measured here is the body the client receives.
/// </summary>
public static class RetrievalJson
{
    public static readonly JsonSerializerOptions Options = Create();

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter());
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);
}
