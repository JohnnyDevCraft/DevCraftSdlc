using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain;
using DevCraft.Core.Speech;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests.Announce;

/// <summary>The toggle, status and Test Announcement routes, and the live wiring to speech (WI-140 R8.4, R9.1, R9.2, R9.5).</summary>
[Collection("Service")]
public sealed class AnnounceApiTests : IClassFixture<ServiceFactory>
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly ServiceFactory _factory;
    private readonly HttpClient _client;

    public AnnounceApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _client = factory.Authorized();
        _factory.Speech.ProbeResult = SpeechProbe.Detected;
        _factory.Speech.Release();
    }

    private SpeechQueue Queue => _factory.Services.GetRequiredService<SpeechQueue>();

    private async Task<JsonObject> PutSettings(Action<JsonObject> change)
    {
        var settings = (await _client.GetFromJsonAsync<JsonObject>("/api/settings"))!;
        change(settings);
        var response = await _client.PutAsJsonAsync("/api/settings", settings);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
    }

    private Task<JsonObject> SetEnabled(bool enabled) => PutSettings(s => s["announce"]!["enabled"] = enabled);

    private async Task<List<string>> SpokenEventually(Func<List<string>, bool> done)
    {
        var deadline = DateTime.UtcNow + Wait;
        while (!done(_factory.Speech.SpokenSnapshot()) && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20);
        }

        return _factory.Speech.SpokenSnapshot();
    }

    // TEST-203
    [Fact]
    public async Task PutSettings_OnlyAnnounceChanged_RestartNotRequired()
    {
        var body = await SetEnabled(true);
        await SetEnabled(false);

        Assert.False(body["restartRequired"]!.GetValue<bool>());
    }

    // TEST-204
    [Fact]
    public async Task PutSettings_OtherFieldChanged_RestartRequired()
    {
        var body = await PutSettings(s => s["automation"]!["loopIntervalSeconds"] = 47);

        Assert.True(body["restartRequired"]!.GetValue<bool>());
    }

    // TEST-205
    [Fact]
    public async Task PutSettings_EnableThenDisable_AppliesWithoutRestart_ClearsQueue()
    {
        await SetEnabled(true);
        Assert.True(Queue.Enabled);
        _factory.Speech.Hold = true;
        Queue.Enqueue(new Utterance("first automatic"));
        Queue.Enqueue(new Utterance("second automatic"));
        await SpokenEventually(s => s.Contains("first automatic"));

        await SetEnabled(false);
        _factory.Speech.Release();
        await Task.Delay(100);

        Assert.False(Queue.Enabled);
        Assert.Contains("first automatic", _factory.Speech.Canceled);
        Assert.DoesNotContain("second automatic", _factory.Speech.SpokenSnapshot());
    }

    // TEST-206
    [Fact]
    public async Task PutSettings_Toggle_PublishesAnnounceEvent()
    {
        using var cancel = new CancellationTokenSource(Wait);
        using var stream = await _client.GetAsync("/api/events", HttpCompletionOption.ResponseHeadersRead, cancel.Token);
        using var reader = new StreamReader(await stream.Content.ReadAsStreamAsync(cancel.Token));
        await reader.ReadLineAsync(cancel.Token);

        await SetEnabled(true);
        await SetEnabled(false);

        string? line;
        while ((line = await reader.ReadLineAsync(cancel.Token)) is not null && !line.Contains("\"kind\":\"announce\""))
        {
        }

        Assert.NotNull(line);
    }

    // TEST-207
    [Fact]
    public async Task Status_ReturnsEnabledBackendAvailabilityGuidance()
    {
        var status = (await _client.GetFromJsonAsync<JsonObject>("/api/announce/status"))!;

        Assert.False(status["enabled"]!.GetValue<bool>());
        Assert.Equal("Test speech", status["backend"]!.GetValue<string>());
        Assert.Contains(status["availability"]!.GetValue<string>(), new[] { "Detected", "Verified" });
        Assert.True(status.ContainsKey("guidance"));
    }

    // TEST-208, TEST-210
    [Fact]
    public async Task Test_WhileDisabled_Queues202_SpeaksAndChangesNothingElse()
    {
        var logsBefore = _factory.WithDb(db => db.FeatureLogs.Count());
        var itemsBefore = _factory.WithDb(db => db.WorkItems.Count());

        var response = await _client.PostAsync("/api/announce/test", null);
        var spoken = await SpokenEventually(s => s.Contains(AnnounceStatus.TestSentence));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Contains(AnnounceStatus.TestSentence, spoken);
        Assert.False((await _client.GetFromJsonAsync<JsonObject>("/api/settings"))!["announce"]!["enabled"]!.GetValue<bool>());
        Assert.Equal((logsBefore, itemsBefore), (_factory.WithDb(db => db.FeatureLogs.Count()), _factory.WithDb(db => db.WorkItems.Count())));
    }

    // TEST-209
    [Fact]
    public async Task Test_BackendUnavailable_Returns409WithGuidance()
    {
        _factory.Speech.ProbeResult = new SpeechProbe(SpeechAvailabilityState.Unavailable, "No speech here.", "Install a voice.");
        Queue.Availability.Probed(_factory.Speech.ProbeResult);

        var response = await _client.PostAsync("/api/announce/test", null);
        var body = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        _factory.Speech.ProbeResult = SpeechProbe.Detected;
        Queue.Probe();

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Install a voice.", body["guidance"]!.GetValue<string>());
        Assert.Equal("No speech here. Install a voice.", body["error"]!.GetValue<string>());
    }

    // TEST-212
    [Fact]
    public async Task Status_WhenUnavailable_ReprobesAndReportsDetected()
    {
        Queue.Availability.Probed(new SpeechProbe(SpeechAvailabilityState.Unavailable, "Not yet.", "Wait."));
        _factory.Speech.ProbeResult = SpeechProbe.Detected;

        var status = (await _client.GetFromJsonAsync<JsonObject>("/api/announce/status"))!;

        Assert.Equal("Detected", status["availability"]!.GetValue<string>());
    }

    [Fact]
    public async Task Enabled_AgentReport_IsSpokenThroughTheQueue()
    {
        await SetEnabled(true);
        try
        {
            var seeded = AnnounceSeed.FeatureRun(_factory, FeatureStatus.Research, AgentRunKind.StepAgent);

            await _client.PostAsJsonAsync($"/api/runs/{seeded.RunId}/complete", new { comment = "Done.", announce = "I found two potential risks." });
            var spoken = await SpokenEventually(s => s.Any(t => t.Contains("I found two potential risks.")));

            var sentence = Assert.Single(spoken, t => t.Contains("I found two potential risks."));
            Assert.Contains("Research is complete.", sentence);
        }
        finally
        {
            await SetEnabled(false);
        }
    }
}
