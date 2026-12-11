using DevCraft.Core.Automation;
using DevCraft.Core.Configuration;
using DevCraft.Core.Launching;

namespace DevCraft.Core.Tests.Launching;

/// <summary>WI-143 R1.1, R1.2, R1.6: VS Code installs found by location and PATH, one entry per real install, stale selections kept.</summary>
public class EditorDiscovererTests
{
    private const string Home = "/Users/me";
    private const string Stable = "/Applications/Visual Studio Code.app";

    private static EditorProbe Probe(IEnumerable<string> files, Dictionary<string, string>? onPath = null, Dictionary<string, string>? links = null)
    {
        var set = files.ToHashSet(StringComparer.Ordinal);
        return new EditorProbe(
            set.Contains,
            name => onPath?.GetValueOrDefault(name),
            path => links?.GetValueOrDefault(path) ?? path,
            Home,
            null,
            null);
    }

    private static IReadOnlyList<EditorInstall> Mac(EditorProbe probe) => new EditorDiscoverer(TerminalPlatform.MacOS, probe).Discover();

    [Fact]
    public void ZeroInstallsReportsHowToInstall()
    {
        var found = Mac(Probe([]));

        var listing = EditorChoice.List(found, new VsCodeSelection());

        Assert.Empty(found);
        Assert.Empty(listing.Items);
        Assert.Equal(EditorChoice.NoneFound, listing.Message);
        Assert.Contains("code.visualstudio.com", EditorChoice.NoneFound, StringComparison.Ordinal);
    }

    [Fact]
    public void OneInstallHasNoPathSuffix()
    {
        var install = Assert.Single(Mac(Probe([Stable])));

        Assert.Equal("Visual Studio Code", install.Name);
        Assert.Equal(Stable, install.Path);
    }

    [Fact]
    public void TwoInstallsSameNameShowPath()
    {
        var found = Mac(Probe([Stable, Home + "/Applications/Visual Studio Code.app"]));

        Assert.Equal(["Visual Studio Code (/Applications)", "Visual Studio Code (~/Applications)"], found.Select(i => i.Name));
        Assert.Equal(2, found.Select(i => i.Id).Distinct().Count());
    }

    [Fact]
    public void PathSymlinkIntoBundleIsOneEntry()
    {
        var found = Mac(Probe(
            [Stable],
            new Dictionary<string, string> { ["code"] = "/opt/homebrew/bin/code" },
            new Dictionary<string, string> { ["/opt/homebrew/bin/code"] = Stable + "/Contents/Resources/app/bin/code" }));

        var install = Assert.Single(found);
        Assert.Equal(Stable, install.Path);
    }

    [Fact]
    public void InsidersListedSeparately()
    {
        var found = Mac(Probe([Stable, "/Applications/Visual Studio Code - Insiders.app"]));

        Assert.Equal(["Visual Studio Code", "Visual Studio Code - Insiders"], found.Select(i => i.Name));
    }

    [Fact]
    public void SavedMissingSelectionReportedStale()
    {
        var found = Mac(Probe([Stable]));
        var saved = new VsCodeSelection { Id = "vscode:/Users/me/Applications/Visual Studio Code.app", Path = Home + "/Applications/Visual Studio Code.app" };

        var listing = EditorChoice.List(found, saved);

        Assert.Equal(saved.Id, listing.Selected);
        var stale = Assert.Single(listing.Items, i => i.Id == saved.Id);
        Assert.False(stale.Available);
        Assert.Equal(saved.Path, stale.Path);
        Assert.Contains("not found", stale.Message, StringComparison.OrdinalIgnoreCase);
        Assert.True(listing.Items.Single(i => i.Path == Stable).Available);
    }

    [Fact]
    public void WindowsFindsUserAndSystemInstallsAndCodeCmdOnPathIsTheSameInstall()
    {
        var user = @"C:\Users\me\AppData\Local\Programs\Microsoft VS Code\Code.exe";
        var system = @"C:\Program Files\Microsoft VS Code\Code.exe";
        var probe = new EditorProbe(
            new HashSet<string> { user, system }.Contains,
            name => name == "code" ? @"C:\Program Files\Microsoft VS Code\bin\code.cmd" : null,
            path => path,
            @"C:\Users\me",
            @"C:\Users\me\AppData\Local",
            @"C:\Program Files");

        var found = new EditorDiscoverer(TerminalPlatform.Windows, probe).Discover();

        Assert.Equal([user, system], found.Select(i => i.Path));
    }

    [Fact]
    public void LinuxFindsPathSnapAndResolvesLinks()
    {
        var probe = new EditorProbe(
            new HashSet<string> { "/snap/bin/code" }.Contains,
            name => name == "code" ? "/usr/bin/code" : null,
            path => path == "/usr/bin/code" ? "/usr/share/code/bin/code" : path,
            "/home/me",
            null,
            null);

        var found = new EditorDiscoverer(TerminalPlatform.Linux, probe).Discover();

        // Launched as found; the resolved target only removes duplicates (PR #16 review S4).
        Assert.Equal(["/usr/bin/code", "/snap/bin/code"], found.Select(i => i.Path));
    }

    /// <summary>
    /// PR #16 review S4: /snap/bin/code links to /usr/bin/snap, which must be started under its own name. The PATH entry and
    /// the snap location are one install, launched as /snap/bin/code; another snap app is not taken for a duplicate.
    /// </summary>
    /// <summary>PR #16 review nit: a stale Insiders selection is labelled as Insiders.</summary>
    [Fact]
    public void StaleInsidersSelectionKeepsItsProductName()
    {
        var saved = new VsCodeSelection { Id = "vscode-insiders:/gone/Code - Insiders.app", Path = "/gone/Code - Insiders.app" };

        var stale = Assert.Single(EditorChoice.List([], saved).Items);

        Assert.Equal("Visual Studio Code - Insiders (not found)", stale.Name);
    }

    [Fact]
    public void LinuxSnapIsLaunchedAsFoundNotAsUsrBinSnap()
    {
        var probe = new EditorProbe(
            new HashSet<string> { "/snap/bin/code", "/snap/bin/code-insiders" }.Contains,
            name => name switch { "code" => "/snap/bin/code", "code-insiders" => "/snap/bin/code-insiders", _ => null },
            path => path.StartsWith("/snap/bin/", StringComparison.Ordinal) ? "/usr/bin/snap" : path,
            "/home/me",
            null,
            null);

        var found = new EditorDiscoverer(TerminalPlatform.Linux, probe).Discover();

        Assert.Equal(["/snap/bin/code", "/snap/bin/code-insiders"], found.Select(i => i.Path));
        Assert.DoesNotContain(found, i => i.Path == "/usr/bin/snap");
    }

    [Fact]
    public void ResolveEmptySelectionUsesFirstDetectedAndStaleIsRefused()
    {
        var found = Mac(Probe([Stable, "/Applications/Visual Studio Code - Insiders.app"]));

        Assert.Equal(Stable, EditorChoice.Resolve(found, new VsCodeSelection()).Install!.Path);
        var stale = EditorChoice.Resolve(found, new VsCodeSelection { Id = "vscode:/gone", Path = "/gone" });
        Assert.Null(stale.Install);
        Assert.Contains("/gone", stale.Error, StringComparison.Ordinal);
        Assert.Equal(EditorChoice.NoneFound, EditorChoice.Resolve([], new VsCodeSelection()).Error);
    }

    [Fact]
    public void ValidateAcceptsEmptyUnchangedOrDetectedAndListsDetectedOtherwise()
    {
        var found = Mac(Probe([Stable]));

        Assert.Null(EditorChoice.Validate("", "", found));
        Assert.Null(EditorChoice.Validate("vscode:/old", "vscode:/old", found));
        Assert.Null(EditorChoice.Validate("", found[0].Id, found));
        var error = EditorChoice.Validate("", "vscode:/nowhere", found);
        Assert.Contains("Visual Studio Code", error, StringComparison.Ordinal);
        Assert.Contains("not detected", error, StringComparison.Ordinal);
    }
}
