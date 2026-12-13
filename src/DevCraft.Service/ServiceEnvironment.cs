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

    private readonly Lock _configGate = new();

    /// <summary>Saves the settings; the automatic merge switch keeps its stored value whatever <paramref name="config"/> holds (WI-145 R3).</summary>
    public void SaveConfig(AppConfig config)
    {
        lock (_configGate)
        {
            config.Automation.AutoMergeEnabled = Config.Automation.AutoMergeEnabled;
            AppConfigStore.Save(AppConfigPath, config);
            Config = config;
        }
    }

    /// <summary>The only writer of the service-wide automatic merge switch (WI-145 R2); returns whether it changed.</summary>
    public bool SetAutoMerge(bool enabled)
    {
        lock (_configGate)
        {
            if (Config.Automation.AutoMergeEnabled == enabled)
            {
                return false;
            }

            Config.Automation.AutoMergeEnabled = enabled;
            try
            {
                AppConfigStore.Save(AppConfigPath, Config);
                return true;
            }
            catch
            {
                Config.Automation.AutoMergeEnabled = !enabled;
                throw;
            }
        }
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
