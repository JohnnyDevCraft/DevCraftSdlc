using DevCraft.Core.ServiceControl;

namespace DevCraft.Core.Tests.ServiceControl;

/// <summary>An installer acts on the folder it is told, not on the package it runs from (WI-160 TEST-061).</summary>
public sealed class ServiceInstallationTests
{
    [Fact]
    public void AllValues_ComeFromTheFolder()
    {
        using var root = new TestDirectory();
        var folder = Path.Combine(root.Path, "install");
        Directory.CreateDirectory(folder);
        var data = Path.Combine(root.Path, "data");
        File.WriteAllText(Path.Combine(folder, "AppConfig.json"), System.Text.Json.JsonSerializer.Serialize(new { DataFolder = data, Api = new { Port = 6123 } }));

        // The package's CLI may inherit this from the terminal; the registered service does not have it.
        var elsewhere = Path.Combine(root.Path, "elsewhere.json");
        File.WriteAllText(elsewhere, "{\"Api\":{\"Port\":6999}}");
        Environment.SetEnvironmentVariable("DEVCRAFT_APPCONFIG", elsewhere);
        ServicePaths paths;
        try
        {
            paths = ServiceInstallation.Paths(folder);
        }
        finally
        {
            Environment.SetEnvironmentVariable("DEVCRAFT_APPCONFIG", null);
        }

        Assert.Equal(Path.Combine(folder, OperatingSystem.IsWindows() ? "devcraft-service.exe" : "devcraft-service"), paths.ServiceExecutable);
        Assert.Equal(Path.Combine(folder, "AppConfig.json"), paths.AppConfigPath);
        Assert.Equal(data, paths.DataFolder);
        Assert.Equal(6123, paths.ApiPort);
    }

    [Fact]
    public void MissingFolder_GivesDefaults_AndCreatesNothing()
    {
        using var root = new TestDirectory();
        var folder = Path.Combine(root.Path, "install");

        var paths = ServiceInstallation.Paths(folder);

        Assert.Equal(5517, paths.ApiPort);
        Assert.False(Directory.Exists(folder));
        Assert.Empty(Directory.EnumerateFileSystemEntries(root.Path));
    }
}
