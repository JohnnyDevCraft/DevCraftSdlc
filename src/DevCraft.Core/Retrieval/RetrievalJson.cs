using System.Text.Json;
using System.Text.Json.Serialization;

namespace DevCraft.Core.Retrieval;

/// <summary>
/// The serializer options retrieval responses are written and measured with: the service's web defaults and string
/// enums, with relaxed escaping so non-ASCII text is sent as UTF-8 rather than six-byte <c>\u</c> escapes (agents read
/// this JSON; no browser renders it as HTML). A body measured here is the body the client receives.
/// </summary>
public static class RetrievalJson
{
    public static readonly JsonSerializerOptions Options = Create();

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        options.Converters.Add(new JsonStringEnumConverter());
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);
}
