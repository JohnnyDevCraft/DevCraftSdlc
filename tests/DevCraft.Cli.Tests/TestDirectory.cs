using Microsoft.Data.Sqlite;

namespace DevCraft.Cli.Tests;

public sealed class TestDirectory : IDisposable
{
    public TestDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"devcraft-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public void Dispose()
    {
        if (!Directory.Exists(Path))
        {
            return;
        }

        // Code under test (devcraft migrate, for one) opens SQLite with the default pooled connection string, so a
        // disposed context leaves its connection idle in the pool with the database file still open. Windows will not
        // delete an open file, so close the idle pooled connections first.
        SqliteConnection.ClearAllPools();

        // Git marks object files read-only, which blocks deletion on Windows.
        foreach (string file in Directory.EnumerateFiles(Path, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        // Windows can hold a just-closed file briefly (antivirus, indexer); retry a few times before failing.
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Delete(Path, recursive: true);
                return;
            }
            catch (IOException) when (attempt < 5)
            {
                Thread.Sleep(100 * attempt);
            }
        }
    }
}
