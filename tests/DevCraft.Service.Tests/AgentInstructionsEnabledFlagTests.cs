using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Automation;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests;

/// <summary><c>GET /api/agent-instructions</c> honors <c>AppConfig.Situation.Enabled</c> (R7.7, TASK-076).</summary>
[Collection("Service")]
public class AgentInstructionsEnabledFlagTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public AgentInstructionsEnabledFlagTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    private async Task<string> Text(bool enabled)
    {
        var environment = _factory.Services.GetRequiredService<ServiceEnvironment>();
        var before = environment.Config.Situation.Enabled;
        environment.Config.Situation.Enabled = enabled;
        try
        {
            var body = await _factory.Authorized().GetFromJsonAsync<JsonObject>("/api/agent-instructions");
            return body!["text"]!.GetValue<string>();
        }
        finally
        {
            environment.Config.Situation.Enabled = before;
        }
    }

    [Fact]
    public async Task SectionOmittedWhenDisabled()
    {
        var text = await Text(enabled: false);

        Assert.DoesNotContain(DevCraftAgentPreamble.SituationalHeading, text);
        Assert.DoesNotContain("/api/sa-log", text);
        Assert.Contains("Activate DevCraft", text);
    }

    [Fact]
    public async Task SectionPresentWhenEnabled()
    {
        var text = await Text(enabled: true);

        Assert.Contains(DevCraftAgentPreamble.SituationalAwareness(), text);
        Assert.Contains("/api/sa-log", text);
        Assert.DoesNotContain(_factory.Token, text);
        Assert.True(text.IndexOf(DevCraftAgentPreamble.SituationalHeading, StringComparison.Ordinal) < text.IndexOf("Activate DevCraft", StringComparison.Ordinal));
    }
}
