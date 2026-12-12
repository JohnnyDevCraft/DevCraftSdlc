using DevCraft.Core.Domain;
using DevCraft.Core.ManagerSync.Directives;
using DevCraft.Core.Tests;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests.LocalGit;

/// <summary>
/// TEST-130 (WI-143 R10.1, A5), changed by WI-145 TEST-514: with automatic merge off no tick merges locally, at any automation
/// level; a Manager directive never does; and the only automatic caller is the engine's verified merge.
/// </summary>
[Collection("Service")]
public sealed class MergeLocallyCallersTests : IClassFixture<ServiceFactory>, IDisposable
{
    private readonly ServiceFactory _factory;
    private readonly GitSandbox _sandbox = new();

    public MergeLocallyCallersTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    public void Dispose() => _sandbox.Dispose();

    [Fact]
    public async Task NoEngineOrDirectivePathCallsMergeLocally()
    {
        var seeded = Enum.GetValues<AutomationLevel>().Select(level => LocalRepoSeed.Approved(_factory, _sandbox, level)).ToList();
        var coordinator = _factory.Services.GetRequiredService<TickCoordinator>();

        for (var i = 0; i < 3; i++)
        {
            await coordinator.TickAsync(startup: false, CancellationToken.None);
        }

        foreach (var s in seeded)
        {
            Assert.Empty(_sandbox.Must(s.Copy, "rev-list", "--merges", "main").Trim());
            Assert.Equal(FeatureStatus.Approval, _factory.WithDb(db => db.Features.Single(f => f.Id == s.FeatureId).Status));
        }

        var types = typeof(ManagerDirectiveTypes).GetFields().Select(f => (string)f.GetValue(null)!).ToList();
        Assert.DoesNotContain(types, t => t.Contains("Merge", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void OnlyTheEngineAndTheOperatorsEndpointsUseLocalMerge()
    {
        var source = Path.Combine(SourceRoot(), "src");
        var callers = Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(f), @"new (Core\.Git\.)?LocalMerge\("))
            .Select(Path.GetFileName).Order().ToList();

        Assert.Equal(["AutomationEngine.Validation.cs", "FeatureOperations.cs", "LocalMergeFlags.cs"], callers);
    }

    private static string SourceRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder!.FullName, "Directory.Build.props")))
        {
            folder = folder.Parent;
        }

        return folder.FullName;
    }
}
