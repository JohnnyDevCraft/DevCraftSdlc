using DevCraft.Cli.Settings;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>A browser launcher that records the URLs it was asked to open.</summary>
internal sealed class RecordingBrowserLauncher : IBrowserLauncher
{
    public List<string> Opened { get; } = [];

    public bool Open(string url)
    {
        Opened.Add(url);
        return true;
    }
}

/// <summary>A clock that moves only when the sign-in wait sleeps, so ten minutes pass instantly.</summary>
internal sealed class FakeSignInClock
{
    public DateTimeOffset Now { get; private set; } = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    public List<TimeSpan> Delays { get; } = [];

    public int CancelAfterDelays { get; set; } = int.MaxValue;

    public void Delay(TimeSpan delay)
    {
        Delays.Add(delay);
        Now += delay;
    }

    public bool CancelRequested() => Delays.Count >= CancelAfterDelays;

    public TrelloSignInWait Wait() => new(() => Now, Delay, CancelRequested);
}

/// <summary>Settings dependencies for tests: a temp profile with soul.md and configure.json, and recording seams.</summary>
internal static class SettingsTestDependencies
{
    public const string ProfileConfigure = "{ \"SituationEnabled\": true, \"SituationScale\": \"weeks\", \"FeatureTypes\": [\"bug\"], \"SupportedClients\": [] }";

    public static SettingsDependencies Create(string folder, RecordingServiceManager? manager = null, RecordingBrowserLauncher? browser = null, FakeSignInClock? clock = null)
    {
        string profile = Directory.CreateDirectory(Path.Combine(folder, "home", ".DevCraft")).FullName;
        string soul = Path.Combine(profile, "soul.md");
        if (!File.Exists(soul))
        {
            File.WriteAllText(soul, "# SOUL.md" + Environment.NewLine);
            SoulAnswersStore.Save(soul, new SoulSetupAnswers("John", "Writes software.", "Jarvis", "Concise.", "claude"));
            File.WriteAllText(Path.Combine(profile, "configure.json"), ProfileConfigure);
        }

        manager ??= new RecordingServiceManager();
        return new SettingsDependencies(
            () => manager,
            browser ?? new RecordingBrowserLauncher(),
            (clock ?? new FakeSignInClock()).Wait(),
            () => new StartupContext(folder, profile, soul));
    }

    public static string ProfileConfigurePath(string folder) => Path.Combine(folder, "home", ".DevCraft", "configure.json");
}
