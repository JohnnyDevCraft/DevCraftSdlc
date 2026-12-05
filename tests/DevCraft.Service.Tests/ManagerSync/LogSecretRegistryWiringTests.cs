using DevCraft.Core.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>TASK-042: a secret registered at runtime is masked by the service's own log writer (R15).</summary>
[Collection("Service")]
public class LogSecretRegistryWiringTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public LogSecretRegistryWiringTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    [Fact]
    public void RuntimeSecretIsMaskedInTheServiceLog()
    {
        var registry = _factory.Services.GetRequiredService<ILogSecretRegistry>();
        var log = _factory.Services.GetRequiredService<IServiceActivityLog>();

        registry.Register("runtimerefreshtoken0123456789abcdef");
        log.Log(LogLevel.Warning, "Manager", "refresh", "refresh used runtimerefreshtoken0123456789abcdef");

        var logs = Path.Combine(_factory.DataFolder, "logs");
        var text = string.Concat(Directory.GetFiles(logs, "service-*.jsonl").Select(File.ReadAllText));
        Assert.Contains("refresh used ***", text);
        Assert.DoesNotContain("runtimerefreshtoken0123456789abcdef", text);
    }
}
