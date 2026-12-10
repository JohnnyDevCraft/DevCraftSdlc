using DevCraft.Core.Speech;

namespace DevCraft.Core.Tests.Speech;

/// <summary>Each native backend builds a safe process request: explicit file, argument list, text only as data (WI-140 R7.2, R7.3).</summary>
public class SpeechBackendTests
{
    private readonly FakeSpeechProcess _process = new();

    // TEST-170
    [Fact]
    public async Task MacSay_StartsSayWithNoArgsAndTextOnStdin()
    {
        var result = await new MacSayBackend(_process, _ => true).SpeakAsync("Work item 4 is complete.", CancellationToken.None);

        var request = Assert.Single(_process.Requests);
        Assert.Equal(("/usr/bin/say", "Work item 4 is complete."), (request.FileName, request.StdinText));
        Assert.Empty(request.Arguments);
        Assert.Equal(SpeechResultKind.Played, result.Kind);
    }

    // TEST-171
    [Fact]
    public async Task MacSay_TextStartingWithDash_StillOnStdinNotArgs()
    {
        await new MacSayBackend(_process, _ => true).SpeakAsync("-v Zarvox hello", CancellationToken.None);

        var request = Assert.Single(_process.Requests);
        Assert.Empty(request.Arguments);
        Assert.Equal("-v Zarvox hello", request.StdinText);
    }

    // TEST-172
    [Fact]
    public void MacSay_Probe_MissingBinary_UnavailableWithGuidance()
    {
        var probe = new MacSayBackend(_process, _ => false).Probe();

        Assert.Equal(SpeechAvailabilityState.Unavailable, probe.State);
        Assert.Contains("System Settings", probe.Guidance);
    }

    [Fact]
    public async Task MacSay_NonZeroExit_Failed()
    {
        _process.Exit = new SpeechProcessExit(1, "no voice");

        var result = await new MacSayBackend(_process, _ => true).SpeakAsync("Hi", CancellationToken.None);

        Assert.Equal(SpeechResultKind.Failed, result.Kind);
        Assert.Contains("no voice", result.Error);
    }

    // TEST-173
    [Fact]
    public async Task Windows_UsesFullPowerShellPathAndConstantScript()
    {
        var backend = new WindowsSapiBackend(_process, @"C:\Windows\System32", _ => true);

        await backend.SpeakAsync("Planning is complete.", CancellationToken.None);

        var request = Assert.Single(_process.Requests);
        Assert.Equal(Path.Combine(@"C:\Windows\System32", "WindowsPowerShell", "v1.0", "powershell.exe"), request.FileName);
        Assert.Equal(["-NoLogo", "-NoProfile", "-NonInteractive", "-Command", WindowsSapiBackend.Script], request.Arguments);
        Assert.Null(request.StdinText);
    }

    // TEST-174
    [Theory]
    [InlineData("He said \"stop\"")]
    [InlineData("$(Remove-Item C:\\)")]
    [InlineData("a; Stop-Computer")]
    [InlineData("It's 'quoted'")]
    public async Task Windows_TextOnlyInEnvironmentVariable(string text)
    {
        await new WindowsSapiBackend(_process, @"C:\Windows\System32", _ => true).SpeakAsync(text, CancellationToken.None);

        var request = Assert.Single(_process.Requests);
        Assert.Equal(text, request.Environment![WindowsSapiBackend.TextVariable]);
        Assert.DoesNotContain(request.Arguments, a => a.Contains(text));
        Assert.DoesNotContain('"', WindowsSapiBackend.Script);
    }

    // TEST-175
    [Fact]
    public async Task Linux_ArgsAreWaitDoubleDashText()
    {
        var backend = new LinuxSpeechDispatcherBackend(_process, "/opt/bin:/usr/bin", f => f == "/usr/bin/spd-say");

        await backend.SpeakAsync("-e !-!rm", CancellationToken.None);

        var request = Assert.Single(_process.Requests);
        Assert.Equal("/usr/bin/spd-say", request.FileName);
        Assert.Equal(["--wait", "--", "-e !-!rm"], request.Arguments);
        Assert.Null(request.StdinText);
    }

    // TEST-175b: PATH is read with Linux rules on every host (the Windows CI runner split on ';' and joined with '\\').
    [Theory]
    [InlineData("/opt/bin:/usr/bin/", "/usr/bin/spd-say")]
    [InlineData("/opt/bin::/", "/spd-say")]
    public void Linux_Find_UsesColonAndSlashOnEveryHost(string path, string expected)
    {
        var backend = new LinuxSpeechDispatcherBackend(_process, path, f => f == expected);

        Assert.Equal(expected, backend.Find());
    }

    // TEST-176
    [Fact]
    public async Task Linux_NeverUsesPipeStopOrCancelFlags()
    {
        await new LinuxSpeechDispatcherBackend(_process, "/usr/bin", _ => true).SpeakAsync("Hello", CancellationToken.None);

        var options = Assert.Single(_process.Requests).Arguments.TakeWhile(a => a != "--").ToList();
        Assert.DoesNotContain(options, a => a is "-e" or "--pipe-mode" or "-S" or "--stop" or "-C" or "--cancel");
    }

    // TEST-177
    [Fact]
    public async Task Linux_FailedToConnect_ReturnsUnavailableWithGuidance()
    {
        _process.Exit = new SpeechProcessExit(1, "Failed to connect to Speech Dispatcher:\nError: Can't connect to unix socket");

        var result = await new LinuxSpeechDispatcherBackend(_process, "/usr/bin", _ => true).SpeakAsync("Hello", CancellationToken.None);

        Assert.Equal(SpeechResultKind.Unavailable, result.Kind);
        Assert.Contains("speech-dispatcher", result.Guidance);
    }

    // TEST-178
    [Fact]
    public void Linux_Probe_NotOnPath_UnavailableWithGuidance()
    {
        var probe = new LinuxSpeechDispatcherBackend(_process, "/usr/bin:/bin", _ => false).Probe();

        Assert.Equal(SpeechAvailabilityState.Unavailable, probe.State);
        Assert.Contains("espeak-ng", probe.Guidance);
    }

    // TEST-179
    [Fact]
    public void ProcessSpeechProcess_UsesArgumentListNoShellExecuteAndNoWindow()
    {
        var info = ProcessSpeechProcess.StartInfo(new SpeechProcessRequest("/usr/bin/spd-say", ["--wait", "--", "a b; c"], Environment: new Dictionary<string, string> { ["X"] = "y" }));

        Assert.False(info.UseShellExecute);
        Assert.True(info.CreateNoWindow);
        Assert.Equal("", info.Arguments);
        Assert.Equal(["--wait", "--", "a b; c"], info.ArgumentList);
        Assert.Equal("y", info.Environment["X"]);
        Assert.False(info.RedirectStandardInput);
    }

    [Fact]
    public void ProcessSpeechProcess_StdinText_RedirectsInputWithoutBom()
    {
        var info = ProcessSpeechProcess.StartInfo(new SpeechProcessRequest("/usr/bin/say", [], StdinText: "Hi"));

        Assert.True(info.RedirectStandardInput);
        Assert.Empty(info.StandardInputEncoding!.GetPreamble());
    }
}
