using DevCraft.Core.Automation;
using DevCraft.Core.Tests.AutoMerge;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests.AutoMerge;

/// <summary>The whole service on its own data folder with a fake GitHub. A second one on the same root is a restart.</summary>
internal sealed class AcceptanceFactory : ServiceFactory
{
    public AcceptanceFactory(FakeGitHub gitHub, string root)
        : base(root, ownsRoot: false) => GitHub = gitHub;

    public FakeGitHub GitHub { get; }

    protected override void ConfigureTestServices(IServiceCollection services) => services.AddSingleton<IShellRunner>(new AcceptanceShell(GitHub));
}
