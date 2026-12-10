using DevCraft.Cli.Menus;
using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;

namespace DevCraft.Cli.Settings;

/// <summary>
/// DevCraft Settings > DevCraft Announce (WI-140 R9.4): the same status the UI panel shows, the on/off setting in the
/// pre-filled Terminal.Gui form the settings editor uses (it applies without a restart), and Test Announcement. There are
/// no voice, rate, volume, pitch or language controls. The CLI never speaks; the service does (R8.1).
/// </summary>
public sealed class AnnounceScreen(CliSession session)
{
    public const string EditChoice = "Turn Announce on or off";
    public const string TestChoice = "Test Announcement";
    public const string Back = "Back";

    public const string TestQueued = "Test Announcement queued. It plays through the service on this computer.";

    /// <summary>The availability states in words, verbatim with the UI panel's AVAILABILITY_TEXT. Verified never claims it was heard.</summary>
    public static string Availability(string availability) => availability switch
    {
        "Unavailable" => "Unavailable: DevCraft cannot speak on this computer.",
        "Detected" => "Detected: speech was found, but no playback has finished yet.",
        "Verified" => "Verified: the last playback finished without error.",
        _ => availability,
    };

    public static readonly IReadOnlyList<string> Choices = [EditChoice, TestChoice, Back];

    public void Run()
    {
        while (true)
        {
            if (Load() is not { } status)
            {
                return;
            }

            foreach (string line in Lines(status))
            {
                session.Console.WriteStatus(line);
            }

            switch (session.Console.Select($"DevCraft Announce - {(status.Enabled ? "On" : "Off")}", Choices))
            {
                case EditChoice:
                    new SettingsEditor(session, () => null).EditGroup(SettingsGroups.Containing(SettingsGroups.AnnounceEnabled));
                    break;
                case TestChoice:
                    Test(status);
                    break;
                default:
                    return;
            }
        }
    }

    /// <summary>The status lines: setting, backend, availability, and the reason, guidance and last error when there are any.</summary>
    public static IReadOnlyList<string> Lines(AnnounceStatusResponse status)
    {
        List<string> lines =
        [
            $"Announce: {(status.Enabled ? "on" : "off")}",
            $"Speech: {status.Backend}",
            $"Availability: {Availability(status.Availability)}",
        ];
        if (!string.IsNullOrWhiteSpace(status.Reason))
        {
            lines.Add($"Reason: {status.Reason}");
        }

        if (!string.IsNullOrWhiteSpace(status.Guidance))
        {
            lines.Add($"What to do: {status.Guidance}");
        }

        if (!string.IsNullOrWhiteSpace(status.LastError))
        {
            lines.Add($"Last error: {status.LastError}");
        }

        return lines;
    }

    /// <summary>While speech is Unavailable the UI disables the button; the CLI shows the guidance and sends nothing.</summary>
    public void Test(AnnounceStatusResponse status)
    {
        if (status.Availability == "Unavailable")
        {
            session.Console.WriteStatus(string.Join(" ", new[] { "Speech is unavailable, so there is nothing to test.", status.Guidance }.Where(t => !string.IsNullOrWhiteSpace(t))));
            return;
        }

        ApiResult<AnnounceStatusResponse> queued = session.Call(ct => session.Client.TestAnnouncementAsync(ct));
        session.Report(queued, TestQueued);
    }

    private AnnounceStatusResponse? Load()
    {
        ApiResult<AnnounceStatusResponse> loaded = session.Call(ct => session.Client.GetAnnounceStatusAsync(ct));
        if (!loaded.IsSuccess || loaded.Value is null)
        {
            session.Report(loaded);
            return null;
        }

        return loaded.Value;
    }
}
