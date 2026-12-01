using DevCraft.Cli;
using DevCraft.Core.ServiceControl;

namespace DevCraft.Cli.Tests;

public class V2CommandsTests
{
    private sealed class FakeManager : IServiceManager
    {
        public List<string> Calls { get; } = [];
        public ServiceState State { get; set; } = ServiceState.Stopped;
        public ServiceResult Next { get; set; } = ServiceResult.Success;

        public ServiceResult Install() { Calls.Add("install"); return Next; }
        public ServiceResult Uninstall() { Calls.Add("uninstall"); return Next; }
        public ServiceResult Start() { Calls.Add("start"); return Next; }
        public ServiceResult Stop() { Calls.Add("stop"); return Next; }
        public ServiceStatus Status() { Calls.Add("status"); return new ServiceStatus(State); }
    }

    [Theory]
    [InlineData("install")]
    [InlineData("uninstall")]
    [InlineData("start")]
    [InlineData("stop")]
    public void Service_Verb_CallsManager(string verb)
    {
        var manager = new FakeManager();
        var output = new StringWriter();

        var code = V2Commands.Service([verb], manager, output);

        Assert.Equal(0, code);
        Assert.Equal([verb], manager.Calls);
    }

    [Fact]
    public void Service_StatusJson_PrintsState()
    {
        var manager = new FakeManager { State = ServiceState.Running };
        var output = new StringWriter();

        V2Commands.Service(["status", "--json"], manager, output);

        Assert.Contains("\"state\":\"Running\"", output.ToString());
    }

    [Fact]
    public void Service_Failure_ReturnsNonZeroWithReason()
    {
        var manager = new FakeManager { Next = ServiceResult.Fail("launchctl bootstrap failed: denied") };
        var output = new StringWriter();

        var code = V2Commands.Service(["start", "--json"], manager, output);

        Assert.Equal(1, code);
        Assert.Contains("denied", output.ToString());
    }

    [Fact]
    public void Service_UnknownVerb_PrintsUsage()
    {
        var output = new StringWriter();

        var code = V2Commands.Service(["dance"], new FakeManager(), output);

        Assert.Equal(2, code);
        Assert.Contains("devcraft service install|uninstall|start|stop|status", output.ToString());
    }
}
