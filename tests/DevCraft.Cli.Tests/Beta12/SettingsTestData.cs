using System.Net;
using System.Text.Json.Nodes;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>Settings JSON as the service returns it, with keys the CLI never shows (Beta 12 TEST-060, TEST-061).</summary>
internal static class SettingsTestData
{
    public const string StoredConnection = "Server=db.local;Database=devcraft;User Id=dev;Password=s3cr3t-pa55;";

    public static JsonObject Settings() => JsonNode.Parse("""
        {
          "dataFolder": "/data/devcraft",
          "database": { "provider": "SqlServer", "connectionString": "Server=db.local;Database=devcraft;User Id=dev;Password=s3cr3t-pa55;" },
          "api": { "port": 5517 },
          "automation": { "maxConcurrentAgents": 2, "agentTimeoutMinutes": 60, "maxBlockResolutionAttempts": 3, "loopIntervalSeconds": 60, "autoMergeEnabled": false },
          "builtInAgents": { "system": "Claude", "model": "sonnet", "thinkingLevel": "medium" },
          "git": { "branchTemplate": "{user}/{type}/{ticket}-{description}", "branchVariables": { "user": "john" }, "baseBranch": "main" },
          "shell": { "executable": "/bin/zsh" },
          "situation": { "enabled": true, "scale": "weeks", "summaryAgent": { "system": "", "model": "", "thinkingLevel": "" } },
          "logging": { "retentionDays": 14, "maxFileSizeMb": 50, "minimumLevel": "Debug" },
          "terminal": { "default": "terminal" },
          "editor": { "vsCode": { "id": "vscode:/Applications/Visual Studio Code.app", "path": "/Applications/Visual Studio Code.app" } },
          "assist": { "lastAgent": { "system": "Claude", "model": "opus", "thinkingLevel": "high" } },
          "announce": { "enabled": false },
          "featureTypes": [ "enabler", "bug", "story" ],
          "unknownKey": { "keep": [ 1, 2, 3 ] }
        }
        """)!.AsObject();

    /// <summary>A fake service with settings, agent systems and terminals; PUT answers like the real service.</summary>
    public static FakeApi Api(JsonObject? settings = null)
    {
        var text = (settings ?? Settings()).ToJsonString();
        return new FakeApi()
            .On("GET", "/api/settings", text)
            .On("PUT", "/api/settings", new { ok = true, restartRequired = true })
            .On("GET", "/api/agent-systems", new[] { TestData.System("Claude"), TestData.System("Codex", true, "gpt-5") })
            .On("GET", "/api/terminals", new
            {
                platform = "MacOS",
                @default = "terminal",
                selected = "terminal",
                terminals = new[] { new { id = "terminal", name = "Terminal", available = true }, new { id = "iterm", name = "iTerm2", available = true } },
            });
    }

    /// <summary>The last body sent with PUT /api/settings.</summary>
    public static JsonObject LastPut(FakeApi api) =>
        JsonNode.Parse(api.Sent("PUT", "/api/settings").Last().Body!)!.AsObject();

    public static (HttpStatusCode, string) Ok(JsonObject body) => (HttpStatusCode.OK, body.ToJsonString());
}
