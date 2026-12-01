using System.Security.Cryptography;
using DevCraft.Core.Configuration;

namespace DevCraft.Service;

/// <summary>
/// Locations and secrets of the running service: <c>AppConfig.json</c> beside the binary (RT-3), <c>soul.md</c> beside
/// it (RT-10), the data folder (database, images, prompts, run logs) and the API token (RT-11).
/// </summary>
public sealed class ServiceEnvironment
{
    public ServiceEnvironment()
    {
        AppConfigPath = DataFolders.AppConfigPath();
        AppConfigStore.Merge(AppConfigPath);
        Config = AppConfigStore.Load(AppConfigPath);
        InstallFolder = Path.GetDirectoryName(Path.GetFullPath(AppConfigPath))!;
        DataFolder = ResolveDataFolder(Config);
        Directory.CreateDirectory(DataFolder);
        Directory.CreateDirectory(ImagesFolder);
        Token = LoadOrCreateToken(Path.Combine(DataFolder, "api-token"));
    }

    public string AppConfigPath { get; }
    public string InstallFolder { get; }
    public AppConfig Config { get; private set; }
    public string DataFolder { get; }
    public string ImagesFolder => Path.Combine(DataFolder, "images");
    public string SoulPath => Path.Combine(InstallFolder, "soul.md");
    public string Token { get; }

    public string Soul => File.Exists(SoulPath) ? File.ReadAllText(SoulPath) : "";

    public void SaveConfig(AppConfig config)
    {
        AppConfigStore.Save(AppConfigPath, config);
        Config = config;
    }

    public static string ResolveDataFolder(AppConfig config) => DataFolders.Resolve(config);

    private static string LoadOrCreateToken(string path)
    {
        if (File.Exists(path))
        {
            var existing = File.ReadAllText(path).Trim();
            if (existing.Length >= 32)
            {
                return existing;
            }
        }

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        File.WriteAllText(path, token);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        return token;
    }
}
