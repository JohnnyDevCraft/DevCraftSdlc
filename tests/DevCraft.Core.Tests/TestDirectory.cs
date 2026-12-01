using DevCraft.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Tests;

internal sealed class TestDirectory : IDisposable
{
    public TestDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "devcraft-core-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string File(string name) => System.IO.Path.Combine(Path, name);

    public DevCraftDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<DevCraftDbContext>()
            .UseSqlite($"Data Source={File("devcraft.db")};Pooling=False")
            .Options;
        var context = new DevCraftDbContext(options);
        context.Database.EnsureCreated();
        return context;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
