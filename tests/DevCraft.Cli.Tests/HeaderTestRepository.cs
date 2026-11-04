using DevCraft.Cli;

namespace DevCraft.Cli.Tests;

// A real git repository on a committed main branch, for tests that read the branch the way the header does.
internal sealed class HeaderTestRepository : IDisposable
{
    private readonly TestDirectory root = new();
    private readonly ProcessGitRunner git = new();

    public HeaderTestRepository()
    {
        Git("-c", "init.defaultBranch=main", "init", "--quiet");
        Git("config", "user.email", "test@example.com");
        Git("config", "user.name", "Test");
        Git("config", "commit.gpgsign", "false");
        File.WriteAllText(System.IO.Path.Combine(Path, "a.txt"), "one\n");
        Git("add", "a.txt");
        Git("commit", "--quiet", "-m", "first");
    }

    public string Path => root.Path;

    public void SwitchToNewBranch(string name)
    {
        Git("switch", "--quiet", "-c", name);
    }

    public void Dispose()
    {
        root.Dispose();
    }

    private void Git(params string[] arguments)
    {
        TerminalProcessResult result = git.Run(Path, arguments);

        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"git {string.Join(' ', arguments)} failed: {result.StandardError}");
        }
    }
}
