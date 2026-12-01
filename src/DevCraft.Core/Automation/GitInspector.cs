using System.Diagnostics;

namespace DevCraft.Core.Automation;

/// <summary>Reads working copy state with <c>git</c> (RG-14) and clones missing copies (OQ-34).</summary>
public sealed class GitInspector : IGitInspector
{
    public bool Exists(string path) => Directory.Exists(Path.Combine(path, ".git")) || File.Exists(Path.Combine(path, ".git"));

    public bool IsDirty(string path)
    {
        var (exitCode, output) = Run(path, "status", "--porcelain");
        return exitCode != 0 || !string.IsNullOrWhiteSpace(output);
    }

    public void Clone(string remote, string path)
    {
        if (string.IsNullOrWhiteSpace(remote))
        {
            throw new InvalidOperationException($"No remote repository URL to clone into {path}.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var (exitCode, output) = Run(Path.GetDirectoryName(Path.GetFullPath(path))!, "clone", remote, path);
        if (exitCode != 0)
        {
            throw new InvalidOperationException($"git clone {remote} failed: {output}");
        }
    }

    public string? CurrentBranch(string path)
    {
        var (exitCode, output) = Run(path, "symbolic-ref", "--quiet", "--short", "HEAD");
        return exitCode == 0 && !string.IsNullOrWhiteSpace(output) ? output.Trim() : null;
    }

    public string DefaultBranch(string path)
    {
        var (exitCode, output) = Run(path, "symbolic-ref", "--quiet", "--short", "refs/remotes/origin/HEAD");
        if (exitCode == 0 && output.Trim().StartsWith("origin/", StringComparison.Ordinal))
        {
            return output.Trim()["origin/".Length..];
        }

        foreach (var candidate in new[] { "main", "master" })
        {
            if (Run(path, "rev-parse", "--verify", "--quiet", "refs/heads/" + candidate).ExitCode == 0)
            {
                return candidate;
            }
        }

        return "main";
    }

    public bool Checkout(string path, string branch)
    {
        if (Run(path, "checkout", branch).ExitCode != 0)
        {
            return false;
        }

        Run(path, "pull", "--ff-only");
        return true;
    }

    public GitResult AddAll(string path) => Result(Run(path, "add", "-A"));

    public bool HasStagedChanges(string path) => Run(path, "diff", "--cached", "--quiet").ExitCode != 0;

    public GitResult Commit(string path, string message) => Result(Run(path, "commit", "-m", message));

    public GitResult PushWithUpstream(string path, string branch) => Result(Run(path, "push", "-u", "origin", branch));

    private static GitResult Result((int ExitCode, string Output) run) => new(run.ExitCode == 0, run.Output);

    private static (int ExitCode, string Output) Run(string workingDirectory, params string[] arguments)
    {
        var info = new ProcessStartInfo("git")
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        using var process = Process.Start(info) ?? throw new InvalidOperationException("Could not start git.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        return (process.ExitCode, output.Result + error.Result);
    }
}
