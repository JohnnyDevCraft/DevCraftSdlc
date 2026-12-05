using System.Text.Json;
using System.Text.Json.Serialization;

namespace DevCraft.Core.ManagerSync.Api;

/// <summary>JSON settings for the Manager wire: explicit snake_case names on every type, enums as their names, nulls omitted, UTC <c>Z</c> timestamps.</summary>
public static class ManagerSyncJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        Converters = { new JsonStringEnumConverter(), new ManagerSyncUtcTimestampConverter() },
    };
}
