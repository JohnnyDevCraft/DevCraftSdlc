using DevCraft.Cli;

namespace DevCraft.Cli.Tests;

[Collection("Console header")]
public sealed class CliHeaderContextCacheTests : IDisposable
{
    [Fact]
    public void Current_KeepsStartupBranchUntilRefreshed()
    {
        using HeaderTestRepository repository = new();
        CliHeaderContextCache.Initialize(repository.Path);

        repository.SwitchToNewBranch("topic");

        Assert.Equal("main", CliHeaderContextCache.Current.GitBranch);
    }

    [Fact]
    public void Refresh_ShowsBranchSwitchedSinceInitialize()
    {
        using HeaderTestRepository repository = new();
        CliHeaderContextCache.Initialize(repository.Path);
        repository.SwitchToNewBranch("topic");

        CliHeaderContextCache.Refresh();

        Assert.Equal("topic", CliHeaderContextCache.Current.GitBranch);
    }

    [Fact]
    public void Refresh_OutsideGit_ShowsNoGit()
    {
        using TestDirectory folder = new();
        CliHeaderContextCache.Initialize(folder.Path);

        CliHeaderContextCache.Refresh();

        Assert.Equal(("no git", null), (CliHeaderContextCache.Current.GitBranch, CliHeaderContextCache.Current.GitDivergence));
    }

    public void Dispose()
    {
        CliHeaderContextCache.Initialize(Environment.CurrentDirectory);
    }
}
