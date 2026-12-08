using System.Text.RegularExpressions;

namespace DevCraft.Cli.Tests.Versioning;

/// <summary>
/// A text-level view of a workflow file under <c>.github/workflows</c>: the top-level preamble, each job's block and
/// its ordered steps. Deliberately minimal (no YAML library in the test projects); CI runs the real YAML.
/// </summary>
internal sealed class WorkflowFile
{
    private WorkflowFile(string text) => Text = text.Replace("\r\n", "\n", StringComparison.Ordinal);

    public string Text { get; }

    public static WorkflowFile Load(string name) =>
        new(File.ReadAllText(Path.Combine(Path.GetDirectoryName(ProductVersionFile.RepoPropsPath())!, ".github", "workflows", name)));

    /// <summary>Everything before the <c>jobs:</c> line.</summary>
    public string Preamble => Text[..Text.IndexOf("\njobs:\n", StringComparison.Ordinal)];

    /// <summary>The lines of one job, from its <c>  name:</c> key to the next job.</summary>
    public string Job(string id)
    {
        Match start = Regex.Match(Text, $"^  {Regex.Escape(id)}:\\n", RegexOptions.Multiline);
        Assert.True(start.Success, $"Job '{id}' not found.");
        Match next = Regex.Match(Text[(start.Index + start.Length)..], "^  [A-Za-z0-9_-]+:\\n", RegexOptions.Multiline);
        return next.Success ? Text.Substring(start.Index, start.Length + next.Index) : Text[start.Index..];
    }

    /// <summary>The job's steps in order; a step starts at <c>      - name:</c>.</summary>
    public IReadOnlyList<WorkflowStep> Steps(string id)
    {
        string job = Job(id);
        int stepsAt = job.IndexOf("\n    steps:\n", StringComparison.Ordinal);
        Assert.True(stepsAt >= 0, $"Job '{id}' has no steps.");
        string[] blocks = Regex.Split(job[stepsAt..], "^      - ", RegexOptions.Multiline)[1..];
        return blocks.Select(block =>
        {
            string name = Regex.Match(block, "^name: (.*)$", RegexOptions.Multiline).Groups[1].Value.Trim();
            Match run = Regex.Match(block, "^        run: ?(.*(?:\\n {10,}.*)*)", RegexOptions.Multiline);
            return new WorkflowStep(name, run.Success ? run.Groups[1].Value.Trim() : string.Empty);
        }).ToList();
    }
}
