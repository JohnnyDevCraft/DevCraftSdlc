using System.Text.Json.Nodes;
using DevCraft.Cli.Projects;

namespace DevCraft.Cli.Tests.Beta12;

public sealed class ProjectHandbackTests
{
    private static JsonObject Project() => new() { ["name"] = "Alpha", ["design"] = "design v1", ["theme"] = "theme v1" };

    [Fact]
    public void FolderIsPrivatePerRun()
    {
        using var first = new ProjectHandback(Project());
        using var second = new ProjectHandback(Project());

        Assert.NotEqual(first.Folder, second.Folder);
        Assert.StartsWith("devcraft-", Path.GetFileName(first.Folder), StringComparison.Ordinal);
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(first.Folder));
        }
    }

    [Fact]
    public void DeletedFileIsUnchanged()
    {
        using var handback = new ProjectHandback(Project());
        File.Delete(Path.Combine(handback.Folder, ProjectFields.Design.HandbackFile));
        File.WriteAllText(Path.Combine(handback.Folder, ProjectFields.Theme.HandbackFile), "theme v2");

        var changed = handback.Changed();

        var only = Assert.Single(changed);
        Assert.Equal(ProjectFields.Theme, only.Field);
    }
}
