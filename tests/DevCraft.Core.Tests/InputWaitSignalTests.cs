using System.Diagnostics;
using System.Text.Json.Nodes;
using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.Logging;

namespace DevCraft.Core.Tests;

/// <summary>
/// WI-133 TASK-036 to TASK-038, TEST-074 to TEST-076: the Claude Code wait signal. Hooks are added only for claude Feature
/// runs on POSIX hosts whose arguments do not already pass --settings or --bare; everything else stays timeout-only.
/// </summary>
public class InputWaitSignalTests
{
    private static readonly OperatorShell Unix = new("/bin/zsh", windows: false);

    private static AgentSystem Claude(string interactive = "--dangerously-skip-permissions") => new()
    {
        Name = "Claude Code",
        Executable = "claude",
        InteractiveArguments = interactive,
        ModelArg = "--model",
    };

    [Fact]
    public void ClaudeFeatureRun_AddsSettingsAndDisallowedAskUserQuestion()
    {
        var command = AgentCommandBuilder.BuildInteractive(Claude(), "opus", null, "/data/prompts/run.md", Unix, waitSettingsFile: "/data/runs/abc.settings.json");

        Assert.Contains("--dangerously-skip-permissions --settings '/data/runs/abc.settings.json' --disallowedTools AskUserQuestion --model 'opus'", command);
    }

    [Fact]
    public void ClaudeFeatureRun_Posix_HooksApply()
    {
        Assert.True(InputWaitSignal.Applies(Claude(), featureRun: true, TerminalPlatform.Linux));
        Assert.True(InputWaitSignal.Applies(Claude(), featureRun: true, TerminalPlatform.MacOS));
        Assert.True(InputWaitSignal.Applies(new AgentSystem { Name = "C", Executable = "/usr/local/bin/claude", InteractiveArguments = "" }, true, TerminalPlatform.Linux));
    }

    [Fact]
    public void CodexFeatureRun_NoHookArguments()
    {
        var codex = new AgentSystem { Name = "Codex", Executable = "codex", InteractiveArguments = "--yolo" };

        Assert.False(InputWaitSignal.Applies(codex, featureRun: true, TerminalPlatform.Linux));
    }

    [Fact]
    public void ClaudeConversation_And_WorkItemInit_NoHookArguments()
    {
        Assert.False(InputWaitSignal.Applies(Claude(), featureRun: false, TerminalPlatform.Linux));
        Assert.DoesNotContain("--settings", AgentCommandBuilder.BuildInteractive(Claude(), "opus", null, "/p.md", Unix));
    }

    [Fact]
    public void ClaudeFeatureRun_Windows_NoHookArguments()
    {
        Assert.False(InputWaitSignal.Applies(Claude(), featureRun: true, TerminalPlatform.Windows));
    }

    [Theory]
    [InlineData("--dangerously-skip-permissions --settings /home/me/s.json")]
    [InlineData("--bare --dangerously-skip-permissions")]
    [InlineData("--settings=/home/me/s.json")]
    public void ClaudeFeatureRun_ArgsAlreadyHaveSettingsOrBare_NoHookArguments(string interactive)
    {
        Assert.False(InputWaitSignal.Applies(Claude(interactive), featureRun: true, TerminalPlatform.Linux));
        Assert.True(InputWaitSignal.HooksDisabledByArguments(Claude(interactive)));
    }

    [Fact]
    public void Settings_HasStopPromptAndNotificationHooks_RunningTheRunScript()
    {
        var settings = JsonNode.Parse(InputWaitSignal.Settings("/data/runs/abc.hook.sh", Unix))!["hooks"]!;

        Assert.Contains("'/data/runs/abc.hook.sh' stop", settings["Stop"]![0]!["hooks"]![0]!["command"]!.GetValue<string>());
        Assert.Contains("'/data/runs/abc.hook.sh' prompt", settings["UserPromptSubmit"]![0]!["hooks"]![0]!["command"]!.GetValue<string>());
        var notification = settings["Notification"]![0]!;
        Assert.Equal("idle_prompt|permission_prompt|elicitation_dialog", notification["matcher"]!.GetValue<string>());
        Assert.Contains("'/data/runs/abc.hook.sh' wait", notification["hooks"]![0]!["command"]!.GetValue<string>());
    }

    [Fact]
    public void LastMessageOf_ReadsTheStopPayload_OrTheRawText()
    {
        Assert.Equal("Which database, A or B?", SessionMarkers.LastMessageOf("""{"stop_hook_active":false,"last_assistant_message":"Which database, A or B?"}"""));
        Assert.Equal("plain text", SessionMarkers.LastMessageOf("plain text"));
        Assert.Null(SessionMarkers.LastMessageOf("""{"stop_hook_active":false}"""));
        Assert.Null(SessionMarkers.LastMessageOf("  "));
    }

    private static void Sh(string script, string argument, string stdin)
    {
        var start = new ProcessStartInfo("/bin/sh") { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false };
        start.ArgumentList.Add(script);
        start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        process.StandardInput.Write(stdin);
        process.StandardInput.Close();
        Assert.Equal("", process.StandardOutput.ReadToEnd());
        Assert.True(process.WaitForExit(10_000));
        Assert.Equal(0, process.ExitCode);
    }

    [Fact]
    public void HookScript_Stop_WritesLast_UserPromptSubmit_Clears_IdlePrompt_WritesWait()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // POSIX only: Windows stays timeout-only (Analysis A7).
        }

        using var directory = new TestDirectory();
        var markers = SessionMarkers.For(directory.Path, Guid.NewGuid());
        File.WriteAllText(markers.Hook, InputWaitSignal.HookScript(markers, Unix));

        Sh(markers.Hook, "stop", """{"last_assistant_message":"A or B?"}""");
        Assert.Contains("A or B?", File.ReadAllText(markers.Last));
        Sh(markers.Hook, "wait", """{"notification_type":"auth_success"}""");
        Assert.False(File.Exists(markers.Wait));
        Sh(markers.Hook, "wait", """{"notification_type":"idle_prompt","message":"Claude is waiting for your input"}""");
        Assert.True(File.Exists(markers.Wait));

        Sh(markers.Hook, "prompt", """{"prompt":"use B"}""");

        Assert.False(File.Exists(markers.Wait));
        Assert.False(File.Exists(markers.Last));
    }

    [Fact]
    public void UnixSessionControl_ReadsAndClearsWaitMarkers()
    {
        using var directory = new TestDirectory();
        var runId = Guid.NewGuid();
        var markers = SessionMarkers.For(directory.Path, runId);
        var sessions = new UnixSessionControl(directory.Path, new FakeProcessTable(), TimeSpan.FromSeconds(1), sleep: _ => { });
        var identity = new SessionIdentity(runId, 1, DateTime.UtcNow, 1, "t", null, null);
        Assert.False(sessions.WaitRecorded(identity));
        File.WriteAllText(markers.Wait, "");
        File.WriteAllText(markers.Last, """{"last_assistant_message":"A or B?"}""");

        Assert.True(sessions.WaitRecorded(identity));
        Assert.Equal("A or B?", sessions.LastMessage(identity));
        sessions.ClearWaitMarkers(identity);

        Assert.False(File.Exists(markers.Wait));
        Assert.False(File.Exists(markers.Last));
    }
}

/// <summary>WI-133 TASK-036, TASK-037: the launcher writes the per-run hook files only when the signal applies.</summary>
public class InputWaitLauncherTests
{
    private static AgentLaunch Launch(TestDirectory directory, string interactive = "--dangerously-skip-permissions", bool featureRun = true) => new(
        Guid.NewGuid(),
        new AgentSystem { Name = "Claude Code", Executable = "claude", InteractiveArguments = interactive, ModelArg = "--model" },
        "opus",
        null,
        directory.File("repo"),
        directory.File("prompt.md"),
        directory.File("runs/run.log"),
        "DevCraft",
        FeatureRun: featureRun);

    private static (ShellAgentLauncher Launcher, FakeTerminalOpener Opener) Launcher(RecordingServiceLog? log = null)
    {
        var table = new FakeProcessTable();
        table.Add(4242, 1, 4242, DateTime.UtcNow);
        var opener = new FakeTerminalOpener { OnOpen = script => File.WriteAllText(Path.ChangeExtension(script, ".pid"), "4242") };
        return (new ShellAgentLauncher(new OperatorShell("/bin/zsh", windows: false), opener, TimeSpan.FromSeconds(2), log, processes: table, platform: TerminalPlatform.Linux), opener);
    }

    [Fact]
    public void ClaudeFeatureRun_WritesPrivateHookFiles_AndPassesSettings()
    {
        using var directory = new TestDirectory();
        var (launcher, opener) = Launcher();
        using var _ = launcher;
        var launch = Launch(directory);

        launcher.Start(launch);

        var markers = SessionMarkers.For(directory.File("runs"), launch.RunId);
        Assert.True(File.Exists(markers.Hook));
        Assert.True(File.Exists(markers.Settings));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(markers.Hook));
        }

        var script = File.ReadAllText(opener.Opened.Single());
        // The script quotes the command again for the operator's shell, so check the pieces.
        Assert.Contains("--settings ", script);
        Assert.Contains(markers.Settings, script);
        Assert.Contains("--disallowedTools AskUserQuestion", script);
    }

    [Fact]
    public void NonFeatureRun_NoHookFiles()
    {
        using var directory = new TestDirectory();
        var (launcher, opener) = Launcher();
        using var _ = launcher;
        var launch = Launch(directory, featureRun: false);

        launcher.Start(launch);

        Assert.False(File.Exists(SessionMarkers.For(directory.File("runs"), launch.RunId).Settings));
        Assert.DoesNotContain("--settings", File.ReadAllText(opener.Opened.Single()));
    }

    [Fact]
    public void ArgsHaveBare_TimeoutOnly_LoggedOnce()
    {
        using var directory = new TestDirectory();
        var log = new RecordingServiceLog();
        var (launcher, opener) = Launcher(log);
        using var _ = launcher;

        launcher.Start(Launch(directory, interactive: "--bare --dangerously-skip-permissions"));

        Assert.DoesNotContain("--disallowedTools", File.ReadAllText(opener.Opened.Single()));
        Assert.Single(log.Entries, e => e.Message.Contains("timeout-only", StringComparison.Ordinal));
    }
}
