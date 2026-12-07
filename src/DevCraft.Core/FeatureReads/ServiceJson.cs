using System.Text.Json;
using System.Text.Json.Serialization;

namespace DevCraft.Core.FeatureReads;

/// <summary>
/// The service's JSON options in one place (WI-8 TASK-102): ASP.NET Core's web defaults, enums as strings and cycles
/// ignored. The service configures its HTTP JSON with <see cref="Configure"/>, and size checks serialize with
/// <see cref="Options"/>, so a budget is measured with the encoder the API really uses.
/// </summary>
public static class ServiceJson
{
    public static JsonSerializerOptions Options { get; } = Create();

    /// <summary>Adds the service's settings to options that already have the web defaults.</summary>
    public static void Configure(JsonSerializerOptions options)
    {
        options.Converters.Add(new JsonStringEnumConverter());
        options.ReferenceHandler = ReferenceHandler.IgnoreCycles;
    }

    /// <summary>The serialized form of a value, as the API would write it.</summary>
    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        Configure(options);
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }
}
