using System.Text.RegularExpressions;
using DevCraft.Core.Automation;

namespace DevCraft.Core.Library;

public sealed record LibraryFetchResult<T>(bool Ok, string? Error, T? Value, string? Source)
{
    public static LibraryFetchResult<T> Fail(string error) => new(false, error, default, null);
}

/// <summary>Gets a library repository into a temporary folder for one import (R3.2).</summary>
public interface ILibraryRepoFetcher
{
    /// <summary>Runs <paramref name="use"/> on a fresh copy of the repository. The copy is deleted afterwards.</summary>
    Task<LibraryFetchResult<T>> WithRepoAsync<T>(string url, Func<string, T> use, CancellationToken cancellationToken = default);
}

/// <summary>
/// Shallow-clones a GitHub repository with the operator's own git and credentials into a temporary folder, runs the
/// import, and deletes the folder whatever happens. Only github.com HTTPS and SSH URLs of the form owner/repo are
/// accepted, and the URL is validated before anything reaches the shell. Nothing in the clone is executed (R3.6).
/// </summary>
public sealed partial class GitHubLibraryFetcher(IShellRunner shell, string? tempRoot = null) : ILibraryRepoFetcher
{
    public async Task<LibraryFetchResult<T>> WithRepoAsync<T>(string url, Func<string, T> use, CancellationToken cancellationToken = default)
    {
        var source = Validate(url, out var error);
        if (source is null)
        {
            return LibraryFetchResult<T>.Fail(error!);
        }

        var work = Path.Combine(tempRoot ?? Path.GetTempPath(), "devcraft-library-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            var target = Path.Combine(work, "repo");
            var clone = await shell.RunAsync($"git clone --depth 1 -- {shell.Quote(url.Trim())} {shell.Quote(target)}", work, cancellationToken);
            if (clone.ExitCode != 0)
            {
                var message = string.IsNullOrWhiteSpace(clone.Error) ? clone.Output : clone.Error;
                return LibraryFetchResult<T>.Fail($"git clone failed (exit {clone.ExitCode}): {message.Trim()}");
            }

            Directory.CreateDirectory(target);
            return new LibraryFetchResult<T>(true, null, use(target), source);
        }
        finally
        {
            Delete(work);
        }
    }

    /// <summary>The normalized <c>github.com/owner/repo</c> source for a valid GitHub URL, otherwise null and a reason.</summary>
    public static string? Validate(string? url, out string? error)
    {
        var value = url?.Trim() ?? "";
        var match = HttpsPattern().Match(value);
        if (!match.Success)
        {
            match = SshPattern().Match(value);
        }

        if (!match.Success)
        {
            error = "Enter a GitHub repository URL such as https://github.com/owner/repo.git or git@github.com:owner/repo.git.";
            return null;
        }

        error = null;
        return $"github.com/{match.Groups["owner"].Value}/{match.Groups["repo"].Value}";
    }

    private static void Delete(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return;
        }

        try
        {
            // git writes read-only pack files; clear the flag so Windows can delete them.
            foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(folder, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    [GeneratedRegex(@"^https://github\.com/(?<owner>[A-Za-z0-9](?:[A-Za-z0-9-]{0,38}))/(?<repo>[A-Za-z0-9._-]+?)(?:\.git)?/?$")]
    private static partial Regex HttpsPattern();

    [GeneratedRegex(@"^(?:ssh://)?git@github\.com[:/](?<owner>[A-Za-z0-9](?:[A-Za-z0-9-]{0,38}))/(?<repo>[A-Za-z0-9._-]+?)(?:\.git)?/?$")]
    private static partial Regex SshPattern();
}
