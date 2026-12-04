namespace DevCraft.Cli.Tests.Beta12;

[Collection("Console header")]
public sealed class CliLogoScopeTests : IDisposable
{
    [Fact]
    public void ShowsScopeLine()
    {
        CliScopeHeader.Label = "Scope: Global";
        var global = CliLogoRenderer.Create(new CliHeaderContext("~/x", "main", null));
        CliScopeHeader.Label = "Scope: Dev Craft SDLC";
        var project = CliLogoRenderer.Create(new CliHeaderContext("~/x", "main", null));

        Assert.Equal("Scope: Global", global.ScopeLine);
        Assert.Contains("Scope: Global", global.ToPlainText());
        Assert.Contains("Scope: Dev Craft SDLC", project.ToPlainText());
    }

    [Fact]
    public void CompactHeaderShowsScope()
    {
        CliScopeHeader.Label = "Scope: Global";
        var logo = CliLogoRenderer.Create(new CliHeaderContext("~/x", "main", null));

        var compact = TerminalGuiHeader.Lines(logo, TerminalGuiHeaderMode.Compact);
        var full = TerminalGuiHeader.Lines(logo, TerminalGuiHeaderMode.Full);

        Assert.Contains("Scope: Global", compact.Single());
        Assert.Contains(full, line => line == "Scope: Global");
    }

    [Fact]
    public void NoScopeBeforeTheMenuSetsOne()
    {
        CliScopeHeader.Label = null;
        var logo = CliLogoRenderer.Create(new CliHeaderContext("~/x", "main", null));

        Assert.Null(logo.ScopeLine);
        Assert.DoesNotContain("Scope:", logo.ToPlainText());
    }

    /// <summary>A prompt shown after an <c>await</c> can run on another thread; it must still see the scope.</summary>
    [Fact]
    public void ScopeFlowsToAnotherThread()
    {
        CliScopeHeader.Label = "Scope: Global";
        string? seen = null;
        var thread = new Thread(() => seen = CliScopeHeader.Label);

        thread.Start();
        thread.Join();

        Assert.Equal("Scope: Global", seen);
    }

    public void Dispose() => CliScopeHeader.Label = null;
}
