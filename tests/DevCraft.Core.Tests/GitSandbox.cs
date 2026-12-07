using System.Diagnostics;

namespace DevCraft.Core.Tests;

/// <summary>
/// Real Git repositories in a temp folder for tests: bare remotes, clones and commits, isolated from the machine's Git
/// configuration. Every clone gets local identity and pull settings, so <c>GitInspector</c> works in it no matter what
/// the developer or CI machine has configured globally.
/// </summary>
internal sealed class GitSandbox : IDisposable
{
    private readonly string _globalConfig;

    public GitSandbox()
    {
        Root = Path.Combine(Path.GetTempPath(), "devcraft-git-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        _globalConfig = Path.Combine(Root, "empty.gitconfig");
        File.WriteAllText(_globalConfig, "");
    }

    public string Root { get; }

    /// <summary>A bare remote whose default branch is <paramref name="branch"/>, with one commit on it.</summary>
    public string CreateRemote(string name = "remote", string branch = "main")
    {
        var remote = Path.Combine(Root, name + ".git");
        Must(Root, "init", "--bare", "-b", branch, remote);
        var seed = Path.Combine(Root, name + "-seed");
        Must(Root, "init", "-b", branch, seed);
        Configure(seed);
        Must(seed, "remote", "add", "origin", remote);
        Commit(seed, "README.md", "seed\n", "Initial commit");
        Must(seed, "push", "-u", "origin", branch);
        return remote;
    }

    /// <summary>Clones the remote into a new folder and configures it like a working copy DevCraft would use.</summary>
    public string Clone(string remote, string name)
    {
        var path = Path.Combine(Root, name);
        Must(Root, "clone", remote, path);
        Configure(path);
        return path;
    }

    /// <summary>A repository with commits and no remote at all.</summary>
    public string CreateLocalOnly(string name, string branch = "main")
    {
        var path = Path.Combine(Root, name);
        Must(Root, "init", "-b", branch, path);
        Configure(path);
        Commit(path, "README.md", "local\n", "Initial commit");
        return path;
    }

    public void Commit(string path, string file, string content, string message)
    {
        File.WriteAllText(Path.Combine(path, file), content);
        Must(path, "add", "-A");
        Must(path, "commit", "-m", message);
    }

    /// <summary>Moves the remote's branch forward by one commit from a separate clone.</summary>
    public string AdvanceRemote(string remote, string branch = "main")
    {
        var other = Clone(remote, "advance-" + Guid.NewGuid().ToString("N")[..8]);
        Must(other, "checkout", branch);
        Commit(other, "remote-" + Guid.NewGuid().ToString("N")[..8] + ".txt", "remote\n", "Remote change");
        Must(other, "push", "origin", branch);
        return Head(other);
    }

    public string Head(string path) => Must(path, "rev-parse", "HEAD").Trim();

    public string Upstream(string path) => Must(path, "rev-parse", "@{u}").Trim();

    public string Branch(string path) => Must(path, "rev-parse", "--abbrev-ref", "HEAD").Trim();

    public string Must(string workingDirectory, params string[] arguments)
    {
        var (exitCode, output) = Run(workingDirectory, arguments);
        if (exitCode != 0)
        {
            throw new InvalidOperationException($"git {string.Join(' ', arguments)} failed in {workingDirectory}: {output}");
        }

        return output;
    }

    public (int ExitCode, string Output) Run(string workingDirectory, params string[] arguments)
    {
        var info = new ProcessStartInfo("git")
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        info.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        info.Environment["GIT_CONFIG_GLOBAL"] = _globalConfig;
        info.Environment["GIT_TERMINAL_PROMPT"] = "0";
        foreach (var setting in new[] { "user.name=DevCraft Test", "user.email=test@devcraft.invalid", "commit.gpgsign=false", "pull.rebase=false", "init.defaultBranch=main" })
        {
            info.ArgumentList.Add("-c");
            info.ArgumentList.Add(setting);
        }

        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        using var process = Process.Start(info)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        return (process.ExitCode, output.Result + error.Result);
    }

    /// <summary>
    /// Local settings, so git run by the code under test (with the machine's config) behaves the same. Line-ending
    /// conversion is turned off locally because the sandbox's own git ignores the system config: otherwise, on a machine
    /// with a system <c>core.autocrlf=true</c> (the Windows runners), the code under test checks files out with CRLF
    /// and the sandbox's git then reports them as modified.
    /// </summary>
    private void Configure(string path)
    {
        Must(path, "config", "user.name", "DevCraft Test");
        Must(path, "config", "user.email", "test@devcraft.invalid");
        Must(path, "config", "commit.gpgsign", "false");
        Must(path, "config", "pull.rebase", "false");

        // Git for Windows sets core.autocrlf=true in its system config. The sandbox's own git ignores that config but
        // the code under test does not, so a checkout by the code under test would write CRLF files that the sandbox
        // then reports as modified. Pin line endings per repository so both see the same thing.
        Must(path, "config", "core.autocrlf", "false");
    }

    /// <summary>Deletes a folder, clearing the read-only flag Git puts on object files (which blocks deletion on Windows).</summary>
    public static void DeleteDirectory(string path)
    {
        foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(path, recursive: true);
    }

    public void Dispose()
    {
        try
        {
            DeleteDirectory(Root);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
