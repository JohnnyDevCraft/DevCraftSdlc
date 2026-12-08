using System.Text.RegularExpressions;

namespace DevCraft.Cli.Tests.Versioning;

/// <summary>
/// CI rejects a commit whose desktop npm version is out of step with Directory.Build.props, every desktop installer job
/// syncs the version before packaging, and the release workflow keeps its protections (WI-136). Text-level checks of
/// the workflow files; the YAML itself is proven by the CI runs.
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
    public void CiDesktopAppChecksVersionBeforeSyncOrBuild()
    {
        IReadOnlyList<WorkflowStep> steps = WorkflowFile.Load("ci.yml").Steps("desktop-app");

        int check = IndexOf(steps, s => s.Run == "npm run version:check");
        int firstOther = IndexOf(steps, s => s.Run.Contains("npm ci") || s.Run.Contains("version:sync") || s.Run.Contains("npm run build") || s.Run.Contains("npm test"));

        Assert.True(check >= 0, "ci.yml desktop-app has no 'npm run version:check' step.");
        Assert.True(firstOther >= 0, "ci.yml desktop-app has no install, test or build step.");
        Assert.True(check < firstOther, $"ci.yml desktop-app checks the version at step {check}, after '{steps[firstOther].Name}' (step {firstOther}).");
    }

    [Theory]
    [InlineData("ci.yml", "desktop-installers")]
    [InlineData("release.yml", "desktop")]
    public void EveryDesktopInstallerJobSyncsBeforePackaging(string workflow, string job)
    {
        IReadOnlyList<WorkflowStep> steps = WorkflowFile.Load(workflow).Steps(job);

        int sync = IndexOf(steps, s => s.Run == "npm run version:sync");
        int package = IndexOf(steps, s => s.Run.Contains("npm run ${{ matrix.script }}"));

        Assert.True(package >= 0, $"{workflow} {job} has no packaging step.");
        Assert.True(sync >= 0 && sync < package, $"{workflow} {job} must run 'npm run version:sync' before '{steps[package].Name}'.");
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
    public void WorkflowsContainNoProductVersionLiteral(string workflow)
    {
        string text = WorkflowFile.Load(workflow).Text;
        string version = ProductVersionFile.Read(ProductVersionFile.RepoPropsPath());

        Assert.DoesNotContain(version, text);
        Assert.DoesNotMatch(new Regex(@"\bv\d+\.\d+\.\d+"), text);
    }
}
