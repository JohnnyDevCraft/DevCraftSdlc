using System.Text.Json;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Reads and writes <c>manager-sync.marker</c> in the data folder (D6). <see cref="ManagerEpochGuard"/> checks it before
/// each cycle; <see cref="ManagerChangeScanner"/> moves it forward after each save that hands out revisions, so the marker
/// never trails the counter and a restore to any earlier point is detected (R16, R20).
/// </summary>
public sealed class ManagerEpochMarkerFile(string dataFolder)
{
    public const string FileName = "manager-sync.marker";

    private readonly string _path = Path.Combine(dataFolder, FileName);

    /// <summary>The marker, or null when it is missing or unreadable.</summary>
    public ManagerEpochMarker? Read()
    {
        try
        {
            return File.Exists(_path) ? JsonSerializer.Deserialize<ManagerEpochMarker>(File.ReadAllText(_path)) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public void Write(ManagerEpochMarker marker)
    {
        Directory.CreateDirectory(dataFolder);
        var temporary = _path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(marker));
        File.Move(temporary, _path, overwrite: true);
    }

    /// <summary>
    /// Moves the marker to <paramref name="revision"/> after a save that advanced the counter from
    /// <paramref name="counterBefore"/>. Only a marker of the same epoch that the counter had not fallen below is moved;
    /// anything else is left for the guard to detect as a restore.
    /// </summary>
    public void Advance(Guid epoch, long counterBefore, long revision)
    {
        if (Read() is { } marker && marker.Epoch == epoch && marker.Revision <= counterBefore && marker.Revision < revision)
        {
            Write(marker with { Revision = revision });
        }
    }
}
