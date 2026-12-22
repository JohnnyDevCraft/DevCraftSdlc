using System.Net;
using System.Text.Json;
using DevCraft.Core.ServiceControl;

namespace DevCraft.Core.Tests.ServiceControl;

/// <summary>An upgrade is done only when the new service of this install answers (WI-160 R10, TEST-063, TEST-064).</summary>
public sealed class ServiceVerifierTests
{
    private const string New = "2.0.0";

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    private static readonly ServicePaths Paths = new("/install/devcraft-service", "/home", "/data", 6123);

    private readonly FakeWaitClock _time = new();

    /// <summary>Null answers like a port nobody listens on; the last answer is repeated.</summary>
    private sealed class Answers(params (string Version, string AppConfig)?[] answers) : HttpMessageHandler
    {
        public int Requests { get; private set; }

        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("http://127.0.0.1:6123/api/health", request.RequestUri!.ToString());
            var answer = answers[Math.Min(Requests++, answers.Length - 1)] ?? throw new HttpRequestException("Connection refused");
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new { status = "running", version = answer.Version, appConfig = answer.AppConfig })),
            };
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(Send(request, cancellationToken));
    }

    private ServiceResult Verify(Answers answers) =>
        new ServiceVerifier(new HttpServiceHealth(answers), _time.Clock).Verify(Paths, New, Limit);

    [Fact]
    public void RightVersion_SucceedsAtOnce()
    {
        var result = Verify(new Answers((New, Paths.AppConfigPath)));

        Assert.True(result.Ok, result.Error);
        Assert.Equal(TimeSpan.Zero, _time.Now);
    }

    [Fact]
    public void RightVersion_AfterRefusals_Succeeds()
    {
        var result = Verify(new Answers(null, null, (New, Paths.AppConfigPath)));

        Assert.True(result.Ok, result.Error);
        Assert.Equal(TimeSpan.FromSeconds(1), _time.Now);
    }

    [Fact]
    public void RightVersion_AfterTheOldVersion_Succeeds() =>
        Assert.True(Verify(new Answers(("1.9.0", Paths.AppConfigPath), (New, Paths.AppConfigPath))).Ok);

    /// <summary>A local build adds the commit to its version; only the version counts.</summary>
    [Fact]
    public void BuildMetadata_IsIgnored() =>
        Assert.True(Verify(new Answers((New + "+abc123", Paths.AppConfigPath))).Ok);

    [Fact]
    public void NoAnswer_FailsAtTheLimit()
    {
        var result = Verify(new Answers([null]));

        Assert.False(result.Ok);
        Assert.Equal(Limit, _time.Now);
        Assert.Contains("6123", result.Error);
        Assert.Contains("nothing answered", result.Error);
        Assert.Contains(ServiceLogLocation.Describe(Paths.DataFolder), result.Error);
    }

    [Fact]
    public void WrongVersion_FailsAndNamesIt()
    {
        var result = Verify(new Answers(("1.9.0", Paths.AppConfigPath)));

        Assert.False(result.Ok);
        Assert.Contains("1.9.0", result.Error);
        Assert.Contains(New, result.Error);
    }

    [Fact]
    public void OtherInstall_FailsAndNamesItsSettings()
    {
        var result = Verify(new Answers((New, "/other/AppConfig.json")));

        Assert.False(result.Ok);
        Assert.Contains("/other/AppConfig.json", result.Error);
    }
}
