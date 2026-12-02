using DevCraft.Core.Automation;

namespace DevCraft.Core.Git;

/// <summary>
/// Reads a working copy's <c>origin</c> URL from its git config without running git (ANALYSIS-007). A worktree's
/// <c>.git</c> file is followed through <c>gitdir:</c> and <c>commondir</c> to the shared config. Only when the config
/// cannot be found does it fall back to <c>git remote get-url origin</c>.
/// </summary>
public sealed class GitConfigOriginReader(IShellRunner shell)
{
    public async Task<string?> ReadAsync(string workingCopy, CancellationToken cancellationToken = default)
    {
        var config = ConfigPath(workingCopy);
        if (config is not null)
        {
            try
            {
                return OriginFrom(File.ReadAllLines(config));
            }
            catch (IOException)
            {
            }
        }

        var result = await shell.RunAsync($"git -C {shell.Quote(workingCopy)} remote get-url origin", workingCopy, cancellationToken);
        var url = result.Output.Trim();
        return result.ExitCode == 0 && url.Length > 0 ? url.Split('\n')[0].Trim() : null;
    }

    /// <summary>True when the folder is a git working copy: it has a <c>.git</c> folder or file.</summary>
    public static bool IsWorkingCopy(string folder) =>
        Directory.Exists(Path.Combine(folder, ".git")) || File.Exists(Path.Combine(folder, ".git"));

    private static string? ConfigPath(string workingCopy)
    {
        var dotGit = Path.Combine(workingCopy, ".git");
        string gitDir;
        if (Directory.Exists(dotGit))
        {
            gitDir = dotGit;
        }
        else if (File.Exists(dotGit))
        {
            var line = File.ReadLines(dotGit).FirstOrDefault(l => l.StartsWith("gitdir:", StringComparison.Ordinal));
            if (line is null)
            {
                return null;
            }

            var target = line["gitdir:".Length..].Trim();
            gitDir = Path.GetFullPath(Path.IsPathRooted(target) ? target : Path.Combine(workingCopy, target));
            var commonDirFile = Path.Combine(gitDir, "commondir");
            if (File.Exists(commonDirFile))
            {
                var common = File.ReadAllText(commonDirFile).Trim();
                gitDir = Path.GetFullPath(Path.IsPathRooted(common) ? common : Path.Combine(gitDir, common));
            }
        }
        else
        {
            return null;
        }

        var config = Path.Combine(gitDir, "config");
        return File.Exists(config) ? config : null;
    }

    private static string? OriginFrom(IEnumerable<string> lines)
    {
        var inOrigin = false;
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.StartsWith('['))
            {
                inOrigin = line.Replace(" ", "", StringComparison.Ordinal).Equals("[remote\"origin\"]", StringComparison.OrdinalIgnoreCase);
                continue;
            }

            if (!inOrigin || line.StartsWith('#') || line.StartsWith(';'))
            {
                continue;
            }

            var equals = line.IndexOf('=');
            if (equals > 0 && line[..equals].Trim().Equals("url", StringComparison.OrdinalIgnoreCase))
            {
                var value = line[(equals + 1)..].Trim().Trim('"');
                return value.Length == 0 ? null : value;
            }
        }

        return null;
    }
}
