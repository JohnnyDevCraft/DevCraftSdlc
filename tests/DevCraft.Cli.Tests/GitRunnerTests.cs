using DevCraft.Cli;

namespace DevCraft.Cli.Tests;

public sealed class GitRunnerTests
{
    [Fact]
    public void ProcessGitRunnerRunsGitInTheWorkingDirectory()
    {
        using TestDirectory root = new();
        ProcessGitRunner git = new();

        TerminalProcessResult init = git.Run(root.Path, ["init", "--quiet"]);
        TerminalProcessResult inside = git.Run(root.Path, ["rev-parse", "--is-inside-work-tree"]);

        Assert.Equal(0, init.ExitCode);
        Assert.Equal(0, inside.ExitCode);
        Assert.Equal("true", inside.StandardOutput.Trim());
    }

    [Fact]
    public void ProcessGitRunnerReportsFailuresWithExitCodeAndError()
    {
        using TestDirectory root = new();

        TerminalProcessResult result = new ProcessGitRunner().Run(root.Path, ["rev-parse", "--is-inside-work-tree"]);

        Assert.NotEqual(0, result.ExitCode);
        Assert.NotEmpty(result.StandardError);
    }
    [Fact]
    public void GitRepositoryInfo_AgainstRealRepo_UnbornBranchReportsName()
    {
        using TestDirectory root = new();
        ProcessGitRunner git = new();
        git.Run(root.Path, ["-c", "init.defaultBranch=main", "init", "--quiet"]);
        git.Run(root.Path, ["remote", "add", "origin", "git@github.com:Org/ProjectCodeArc.git"]);

        GitRepositoryInfo info = GitRepositoryInfo.Read(git, root.Path);

        Assert.True(info.IsRepository);
        Assert.Equal("main", info.Branch);
        Assert.Equal("git@github.com:Org/ProjectCodeArc.git", info.RemoteUrl);
    }

    [Fact]
    public void GitRepositoryInfo_AgainstPlainFolder_IsNotARepository()
    {
        using TestDirectory root = new();

        Assert.False(GitRepositoryInfo.Read(new ProcessGitRunner(), root.Path).IsRepository);
    }
}
