using System.Net;
using DevCraft.Cli.Tests.Beta12;
using DevCraft.Core.ServiceControl;

namespace DevCraft.Cli.Tests.ServiceVerbs;

/// <summary>
/// <c>service prepare-upgrade</c> and <c>service verify</c>, which the installers call from the new package. Exit code 2
/// tells an installer that the package is too old to know them, so they never return it (WI-160 TEST-062, TEST-067).
/// </summary>
public sealed class InstallerVerbsTests : IDisposable
{
    private readonly TestDirectory _root = new();
    private readonly StringWriter _output = new();
    private readonly RecordingServiceManager _manager = new();
    private ServicePaths? _paths;
    private TimeSpan _now;

    private string Folder => Path.Combine(_root.Path, "install");

    public void Dispose() => _root.Dispose();

    private int Run(params string[] args) => Run(paths =>
    {
        _paths = paths;
        return _manager;
    }, args);

    private int Run(Func<ServicePaths, IServiceManager> manager, params string[] args) =>
        new InstallerVerbs(manager, new HttpServiceHealth(new Refusing()), new WaitClock(() => _now, by => _now += by)).Run(args, _output);

    /// <summary>Nothing listens.</summary>
    private sealed class Refusing : HttpMessageHandler
    {
        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("Connection refused", null, HttpStatusCode.ServiceUnavailable);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("Connection refused");
    }

    /// <summary>A computer without a service manager.</summary>
    private sealed class NoCommands : ICommandRunner
    {
        public CommandResult Run(string fileName, params string[] arguments) => new(ProcessCommandRunner.CouldNotStart, "No such file or directory");

        public int StartDetached(string fileName, string workingDirectory) => throw new InvalidOperationException("Nothing may be started.");

        public bool IsAlive(int processId) => false;

        public void Kill(int processId) => throw new InvalidOperationException("Nothing may be ended.");
    }

    [Fact]
    public void Prepare_StopsTheServiceOfTheFolder()
    {
        _manager.StopResult = ServiceResult.Success with { Swept = [new SweptProcess(62409, SweepOutcome.Forced)] };

        Assert.Equal(0, Run("prepare-upgrade", "--install-dir", Folder));

        Assert.Equal(["stop"], _manager.Calls);
        Assert.Equal(Folder, Path.GetDirectoryName(_paths!.ServiceExecutable));
        Assert.Contains("62409 (forced)", _output.ToString());
    }

    [Fact]
    public void Prepare_Json_HasTheSameFieldsAsStop()
    {
        Assert.Equal(0, Run("prepare-upgrade", "--install-dir", Folder, "--json"));

        Assert.Equal("""{"ok":true,"error":null,"state":"Stopped","swept":[],"note":null}""", _output.ToString().Trim());
    }

    [Fact]
    public void Prepare_ProcessRemains_ExitsOneAndNamesIt()
    {
        _manager.StopResult = ServiceResult.Fail("devcraft-service is still running (PID 62409).");

        Assert.Equal(1, Run("prepare-upgrade", "--install-dir", Folder));

        Assert.Contains("62409", _output.ToString());
    }

    [Theory]
    [InlineData("prepare-upgrade")]
    [InlineData("prepare-upgrade", "--install-dir")]
    [InlineData("prepare-upgrade", "--install-dir", "--json")]
    [InlineData("verify")]
    [InlineData("verify", "--install-dir", "x", "--timeout", "soon")]
    [InlineData("verify", "--install-dir", "x", "--timeout", "0")]
    public void WrongArguments_ExitOne(params string[] args)
    {
        Assert.Equal(1, Run(args));

        Assert.Empty(_manager.Calls);
        Assert.Contains("--install-dir", _output.ToString());
    }

    [Theory]
    [InlineData("prepare-upgrade")]
    [InlineData("verify")]
    public void UnreadableSettings_ExitOne(string verb)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Path.Combine(Folder, "AppConfig.json"), "{ not json");

        Assert.Equal(1, Run(verb, "--install-dir", Folder));

        Assert.Empty(_manager.Calls);
        Assert.Contains("AppConfig.json", _output.ToString());
    }

    [Fact]
    public void ManagerThrows_ExitOne() =>
        Assert.Equal(1, Run(_ => throw new InvalidOperationException("broken"), "prepare-upgrade", "--install-dir", Folder));

    /// <summary>The real manager and the real process list; the folder is new, nothing is registered in this home.</summary>
    [Fact]
    public void FirstInstall_Succeeds()
    {
        var code = Run(paths => ServiceManagerFactory.Create(paths with { HomeFolder = _root.Path, DataFolder = Path.Combine(_root.Path, "data") }, new NoCommands()),
            "prepare-upgrade", "--install-dir", Folder);

        Assert.True(code == 0, _output.ToString());
        Assert.Contains("nothing to stop", _output.ToString());
        Assert.False(Directory.Exists(Folder));
    }

    [Theory]
    [InlineData(60)]
    [InlineData(5, "--timeout", "5")]
    public void Verify_NoAnswer_ExitsOneAtTheLimit(int seconds, params string[] more)
    {
        Assert.Equal(1, Run(["verify", "--install-dir", Folder, .. more]));

        Assert.Equal(TimeSpan.FromSeconds(seconds), _now);
        Assert.Contains("nothing answered", _output.ToString());
        Assert.Empty(_manager.Calls);
    }

    [Theory]
    [InlineData("prepare-upgrade")]
    [InlineData("VERIFY")]
    public void ServiceCommand_KnowsTheVerbs(string verb)
    {
        // Without a folder nothing is stopped; an unknown verb would exit with 2.
        Assert.Equal(1, V2Commands.Service([verb], _output));
    }
}
