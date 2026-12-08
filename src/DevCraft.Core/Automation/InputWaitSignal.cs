using System.Text.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Automation;

/// <summary>
/// The one provider with a verified input-wait signal (WI-133 R6.2, R6.3, TEST-087): Claude Code hooks, verified on
/// 2.1.337. A per-run <c>--settings</c> file runs a DevCraft-written script on <c>Stop</c> (records the last message),
/// <c>UserPromptSubmit</c> (operator input clears the markers), <c>PreToolUse</c> and <c>PostToolUse</c> (agent activity,
/// such as work after an answered permission prompt or elicitation, clears the wait marker) and <c>Notification</c> for
/// <c>idle_prompt</c>, <c>permission_prompt</c> and <c>elicitation_dialog</c> (writes the wait marker once, so its write
/// time is when the wait began). <c>--disallowedTools AskUserQuestion</c> takes away the question tool. No <c>Stop</c> continuation (PD1). Every other provider, Windows,
/// and argument sets that already pass <c>--settings</c> or <c>--bare</c> have no verified signal: timeout only.
/// </summary>
public static class InputWaitSignal
{
    public const string NotificationMatcher = "idle_prompt|permission_prompt|elicitation_dialog";

    /// <summary>True when a run gets the hooks: a claude Feature run on a POSIX host whose arguments leave hooks on.</summary>
    public static bool Applies(AgentSystem system, bool featureRun, TerminalPlatform platform) =>
        featureRun && platform != TerminalPlatform.Windows && IsClaude(system) && !HooksDisabledByArguments(system);

    public static bool IsClaude(AgentSystem system) =>
        string.Equals(Path.GetFileNameWithoutExtension(system.Executable), "claude", StringComparison.OrdinalIgnoreCase);

    /// <summary>The operator's interactive arguments already pass <c>--settings</c> (ours would conflict) or <c>--bare</c> (hooks off).</summary>
    public static bool HooksDisabledByArguments(AgentSystem system)
    {
        string arguments;
        try
        {
            arguments = AgentCommandBuilder.InteractiveArgumentsOf(system);
        }
        catch (InvalidOperationException)
        {
            return true;
        }

        return arguments.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Any(token => token is "--settings" or "--bare" || token.StartsWith("--settings=", StringComparison.Ordinal));
    }

    /// <summary>
    /// The arguments added after the system's interactive arguments. <c>--disallowedTools</c> takes every value up to the
    /// next flag, so it goes first and the single-value <c>--settings</c> last: whatever follows (the model, or with no
    /// model the opening message) is never read as a tool name (PR #11 review 1).
    /// </summary>
    public static string Arguments(string settingsFile, IShellRunner shell) =>
        $"--disallowedTools AskUserQuestion --settings {shell.Quote(settingsFile)}";

    /// <summary>The per-run settings file: each hook runs the run's script with its event word.</summary>
    public static string Settings(string hookScript)
    {
        JsonArray Hook(string word, string? matcher = null)
        {
            var entry = new JsonObject();
            if (matcher is not null)
            {
                entry["matcher"] = matcher;
            }

            entry["hooks"] = new JsonArray(new JsonObject { ["type"] = "command", ["command"] = $"/bin/sh {Posix(hookScript)} {word}" });
            return new JsonArray(entry);
        }

        var settings = new JsonObject
        {
            ["hooks"] = new JsonObject
            {
                ["Stop"] = Hook("stop"),
                ["UserPromptSubmit"] = Hook("prompt"),
                ["PreToolUse"] = Hook("active", "*"),
                ["PostToolUse"] = Hook("active", "*"),
                ["Notification"] = Hook("wait", NotificationMatcher),
            },
        };
        return settings.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>
    /// The run's hook script (POSIX sh). Its marker paths are written in, so it trusts no environment value. It prints
    /// nothing (UserPromptSubmit output would reach the agent) and always exits 0, so it never blocks the agent. The
    /// Notification matcher is checked again against the payload in case a Claude Code version ignores it.
    /// </summary>
    public static string HookScript(SessionMarkers markers) => $$"""
        #!/bin/sh
        # DevCraft input-wait hook for one Feature run (WI-133). Written by DevCraft at launch; do not edit.
        umask 077
        last={{Posix(markers.Last)}}
        wait={{Posix(markers.Wait)}}
        case "$1" in
          stop)
            cat > "$last.tmp" 2>/dev/null && mv -f "$last.tmp" "$last" ;;
          prompt)
            cat > /dev/null
            rm -f "$last" "$wait" ;;
          active)
            cat > /dev/null
            rm -f "$wait" ;;
          wait)
            payload=$(cat)
            case "$payload" in
              *idle_prompt*|*permission_prompt*|*elicitation_dialog*) [ -e "$wait" ] || : > "$wait" ;;
            esac ;;
          *)
            cat > /dev/null ;;
        esac
        exit 0

        """;

    /// <summary>POSIX single quoting, whatever the operator's shell: the hooks always run under /bin/sh.</summary>
    private static string Posix(string value) => "'" + value.Replace("'", "'\\''") + "'";
}
