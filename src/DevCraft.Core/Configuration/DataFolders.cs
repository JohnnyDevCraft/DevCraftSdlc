namespace DevCraft.Core.Configuration;

public static class DataFolders
{
    /// <summary>The data folder from <c>AppConfig.json</c>, or <c>~/.DevCraft/data</c>; <c>~</c> expands to the home folder.</summary>
    public static string Resolve(AppConfig config)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var folder = string.IsNullOrWhiteSpace(config.DataFolder) ? Path.Combine(home, ".DevCraft", "data") : config.DataFolder;
        if (folder.StartsWith('~'))
        {
            folder = Path.Combine(home, folder.TrimStart('~', '/', '\\'));
        }

        return Path.GetFullPath(folder);
    }

    /// <summary><c>DEVCRAFT_APPCONFIG</c> when set, otherwise <c>AppConfig.json</c> beside the binary.</summary>
    public static string AppConfigPath() =>
        Environment.GetEnvironmentVariable("DEVCRAFT_APPCONFIG") is { Length: > 0 } configured ? configured : AppConfigStore.DefaultPath;
}
