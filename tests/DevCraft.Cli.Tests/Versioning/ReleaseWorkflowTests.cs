using System.Text.RegularExpressions;

namespace DevCraft.Cli.Tests.Versioning;

/// <summary>
/// The release desktop job builds like the PR installer job, the release workflow keeps its protections, and no
/// workflow hardcodes a release tag (WI-136, trimmed by WI-138: the product version comes only from
/// Directory.Build.props, so nothing here reads or compares it). Text-level checks of the workflow files; the YAML
/// itself is proven by the CI runs.
/// </summary>
public sealed class ReleaseWorkflowTests
{
    private static int IndexOf(IReadOnlyList<WorkflowStep> steps, Func<WorkflowStep, bool> match)
    {
        for (int i = 0; i < steps.Count; i++)
        {
            if (match(steps[i]))
            {
                return i;
            }
        }

        return -1;
    }

    [Fact]
    public void ReleaseDesktopJobBuildsLikePrDesktopInstallers()
    {
        static (string[] Runs, string[] Matrix) Shape(string workflow, string job)
        {
            WorkflowFile file = WorkflowFile.Load(workflow);
            IReadOnlyList<WorkflowStep> steps = file.Steps(job);
            int build = IndexOf(steps, s => s.Name == "Build installers");
            Assert.True(build >= 0, $"{workflow} {job} has no 'Build installers' step.");
            string[] runs = steps.Take(build + 1).Select(s => s.Name + " | " + s.Run).ToArray();
            string[] matrix = Regex.Matches(file.Job(job), @"^\s+os: (\S+)\n\s+script: (\S+)$", RegexOptions.Multiline)
                .Select(m => m.Groups[1].Value + " " + m.Groups[2].Value).ToArray();
            return (runs, matrix);
        }

        var pr = Shape("ci.yml", "desktop-installers");
        var release = Shape("release.yml", "desktop");

        Assert.Equal(pr.Runs, release.Runs);
        Assert.Equal(3, pr.Matrix.Length);
        Assert.Equal(pr.Matrix, release.Matrix);
    }

    [Fact]
    public void ReleaseWorkflowDefaultPermissionsAreReadOnly()
    {
        WorkflowFile release = WorkflowFile.Load("release.yml");

        Assert.Contains("\npermissions:\n  contents: read\n", release.Preamble);
        Assert.Single(Regex.Matches(release.Text, "contents: write"));
        Assert.Contains("    permissions:\n      contents: write\n", release.Job("release"));
    }

    [Fact]
    public void ReleaseWorkflowUsesReleaseConcurrencyGroup()
    {
        string preamble = WorkflowFile.Load("release.yml").Preamble;

        Assert.Contains("\nconcurrency:\n  group: release\n  cancel-in-progress: false\n", preamble);
    }

    [Fact]
    public void ReleaseWorkflowPublishesOnlyFromMasterOrMatchingTag()
    {
        string version = WorkflowFile.Load("release.yml").Job("version");

        Assert.Contains("does not match Directory.Build.props version", version);
        Assert.Contains("git ls-remote --exit-code --tags origin \"refs/tags/$tag\"", version);
        Assert.Contains("is already released; nothing to publish.", version);
        Assert.Contains("is not master; building without publishing.", version);
    }

    [Theory]
    [InlineData("ci.yml")]
    [InlineData("release.yml")]
    public void WorkflowsHardcodeNoReleaseTag(string workflow)
    {
        string text = WorkflowFile.Load(workflow).Text;

        Assert.DoesNotMatch(new Regex(@"\bv\d+\.\d+\.\d+"), text);
    }
}
