using System.Text.Json;

namespace DevCraft.Cli;

public static class DevCraftProfileConfigurationWriter
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static void Write(string profileDirectory, DevCraftProfileConfiguration configuration) =>
        WriteIfChanged(profileDirectory, configuration);

    /// <summary>Writes <c>configure.json</c> only when its text would change; returns whether it wrote.</summary>
    public static bool WriteIfChanged(string profileDirectory, DevCraftProfileConfiguration configuration)
    {
        Directory.CreateDirectory(profileDirectory);

        string path = Path.Combine(profileDirectory, "configure.json");
        string json = JsonSerializer.Serialize(configuration, Options);

        if (File.Exists(path) && File.ReadAllText(path) == json)
        {
            return false;
        }

        File.WriteAllText(path, json);
        return true;
    }
}
