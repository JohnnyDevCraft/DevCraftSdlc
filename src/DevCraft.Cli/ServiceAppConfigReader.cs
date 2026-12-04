using System.Text.Json;
using DevCraft.Core.Configuration;

namespace DevCraft.Cli;

/// <summary>The installed service's AppConfig.json, for prompt builders that run without a service call.</summary>
public static class ServiceAppConfigReader
{
    /// <summary>The service settings; defaults when the file is missing or unreadable (the caller only reads URLs and flags).</summary>
    public static AppConfig Load()
    {
        try
        {
            return AppConfigStore.Load(DataFolders.AppConfigPath());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return new AppConfig();
        }
    }
}
