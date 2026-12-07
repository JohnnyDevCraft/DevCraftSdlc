using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Automation;
using DevCraft.Core.Configuration;

namespace DevCraft.Core.Mcp;

/// <summary>Where the MCP server finds the DevCraft API: its base URL, the token file and the profile folder.</summary>
public sealed record McpServerOptions(string ApiBaseUrl, string TokenFile, string ProfileFolder)
{
    public string ApiReferencePath => Path.Combine(ProfileFolder, ApiReferenceWriter.FileName);

    /// <summary>
    /// Defaults come from <c>AppConfig.json</c> (port and data folder) and the standard profile folder; <c>--api</c>,
    /// <c>--token-file</c> and <c>--profile</c> override them.
    /// </summary>
    public static McpServerOptions From(IReadOnlyList<string> args, Func<AppConfig> loadConfig)
    {
        string? Value(string name)
        {
            for (var i = 0; i < args.Count - 1; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                {
                    return args[i + 1];
                }
            }

            return null;
        }

        // Read only when --api or --token-file leaves a value to fill. An unreadable file still gives the defaults,
        // but the reason is kept (S16) so the CLI can show it and the MCP server can log it to stderr.
        AppConfig? config = null;
        string? configError = null;
        AppConfig Config()
        {
            if (config is null)
            {
                try
                {
                    config = loadConfig();
                }
                catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
                {
                    configError = $"Cannot read AppConfig.json ({exception.Message}); using the default port and data folder.";
                    config = new AppConfig();
                }
            }

            return config;
        }

        var apiBaseUrl = Value("--api") ?? $"http://127.0.0.1:{Config().Api.Port}";
        var tokenFile = Value("--token-file") ?? Path.Combine(DataFolders.Resolve(Config()), "api-token");
        var (maxResponseBytes, argumentError) = MaxResponse(Value("--max-response-bytes"));
        return new McpServerOptions(apiBaseUrl, tokenFile, Value("--profile") ?? Library.V1LibraryImporter.DefaultProfileFolder())
        {
            ConfigError = configError,
            MaxResponseBytes = maxResponseBytes,
            ArgumentError = argumentError,
        };
    }

    /// <summary>
    /// <c>--max-response-bytes</c> (WI-8 TASK-607): a positive whole number, at most <see cref="DevCraftMcpServer.BodyLimit"/>.
    /// An invalid value keeps the default and gives the reason to log.
    /// </summary>
    private static (int Bytes, string? Error) MaxResponse(string? text)
    {
        if (text is null)
        {
            return (DevCraftMcpServer.BodyLimit, null);
        }

        if (!int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var bytes) || bytes < 1)
        {
            return (DevCraftMcpServer.BodyLimit, $"--max-response-bytes must be a positive whole number; using {DevCraftMcpServer.BodyLimit}.");
        }

        return (Math.Min(bytes, DevCraftMcpServer.BodyLimit), null);
    }

    /// <summary>The largest tool text, in UTF-8 bytes, returned as a result; anything larger is refused as too large.</summary>
    public int MaxResponseBytes { get; init; } = DevCraftMcpServer.BodyLimit;

    /// <summary>Why a command-line value was not used, for stderr; otherwise null.</summary>
    public string? ArgumentError { get; init; }

    /// <summary>Why <c>AppConfig.json</c> could not be read, when the defaults were used instead; otherwise null.</summary>
    public string? ConfigError { get; init; }
}

/// <summary>
/// A stdio MCP server for the local DevCraft API. Agents call DevCraft through its tools instead of <c>curl</c>, so
/// the call is made by this process, outside the agent's shell sandbox. The token is read from the token file for
/// every call and never appears in a tool result.
/// </summary>
public sealed partial class DevCraftMcpServer(McpServerOptions options, HttpMessageHandler? handler = null, TextWriter? diagnostics = null)
{
    public const string ServerName = "devcraft";
    public const string RequestTool = "devcraft_request";
    public const string ReferenceTool = "devcraft_api_reference";

    /// <summary>
    /// The safety cap on a result (WI-8 R7.1): UTF-8 bytes of the tool text, <c>"HTTP {status} {reason}\n\n" + body</c>.
    /// A larger response is refused with a <c>response_too_large</c> error, never cut.
    /// </summary>
    public const int BodyLimit = 200_000;

    /// <summary>The error code of a refused oversized response.</summary>
    public const string ResponseTooLarge = "response_too_large";

    private static readonly string[] ProtocolVersions = ["2025-06-18", "2025-03-26", "2024-11-05"];
    private static readonly string[] Methods = ["GET", "POST", "PUT", "PATCH", "DELETE"];

    private readonly Api.DevCraftApiConnection _connection = new(options.ApiBaseUrl, options.TokenFile, handler);

    public static string Instructions =>
        $"Use `{RequestTool}` for every DevCraft API call (method, path such as /api/workitems, optional JSON body). " +
        $"Read `{ReferenceTool}` before your first call: it lists the endpoints, examples and the operations that need the operator's approval. " +
        $"For a Feature, start with {FeatureReads.FeatureReadRoutes.Pattern(FeatureReads.FeatureReadRoutes.BootstrapTemplate)}?runId=, then its {FeatureReads.FeatureReadRoutes.Pattern(FeatureReads.FeatureReadRoutes.HandoffTemplate)}, " +
        $"then the log index {FeatureReads.FeatureReadRoutes.Pattern(FeatureReads.FeatureReadRoutes.LogsTemplate)} and exact entry or resource reads. " +
        "Follow nextCursor or nextOffset until hasMore is false; never assume a partial read is complete. " +
        $"A `{ResponseTooLarge}` error means nothing was returned: switch to one of its suggested, narrower requests. " +
        "If a read you need fails, block with the reason instead of guessing.";

    /// <summary>Reads newline-delimited JSON-RPC messages until the input closes.</summary>
    public async Task RunAsync(TextReader input, TextWriter output, CancellationToken cancellationToken = default)
    {
        while (await input.ReadLineAsync(cancellationToken) is { } line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var response = await HandleAsync(line, cancellationToken);
            if (response is not null)
            {
                await output.WriteLineAsync(response);
                await output.FlushAsync(cancellationToken);
            }
        }
    }

    /// <summary>Handles one message; returns the response line, or null for notifications and responses.</summary>
    public async Task<string?> HandleAsync(string line, CancellationToken cancellationToken = default)
    {
        JsonObject? message;
        try
        {
            message = JsonNode.Parse(line) as JsonObject;
        }
        catch (JsonException)
        {
            return Error(null, -32700, "Parse error");
        }

        if (message is null)
        {
            return Error(null, -32600, "Invalid Request");
        }

        var id = message["id"]?.DeepClone();
        var method = message["method"] is JsonValue m && m.TryGetValue<string>(out var name) ? name : null;
        if (method is null || id is null)
        {
            return null; // a notification, or a response to a request this server never sends
        }

        var parameters = message["params"] as JsonObject;
        JsonNode? result = method switch
        {
            "initialize" => Initialize(parameters),
            "ping" => new JsonObject(),
            "tools/list" => new JsonObject { ["tools"] = Tools() },
            "tools/call" => await CallAsync(parameters, cancellationToken),
            _ => null,
        };

        return result is null ? Error(id, -32601, $"Method not found: {method}") : Result(id, result);
    }

    private static JsonObject Initialize(JsonObject? parameters)
    {
        var requested = parameters?["protocolVersion"] is JsonValue v && v.TryGetValue<string>(out var version) ? version : null;
        return new JsonObject
        {
            ["protocolVersion"] = requested is not null && ProtocolVersions.Contains(requested) ? requested : ProtocolVersions[0],
            ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
            ["serverInfo"] = new JsonObject { ["name"] = ServerName, ["version"] = typeof(DevCraftMcpServer).Assembly.GetName().Version?.ToString(3) ?? "0.0.0" },
            ["instructions"] = Instructions,
        };
    }

    private static JsonArray Tools() =>
    [
        new JsonObject
        {
            ["name"] = RequestTool,
            // Claude Code shows results up to this size inline instead of saving them to a file (WI-8 TASK-605).
            ["_meta"] = new JsonObject { ["anthropic/maxResultSizeChars"] = BodyLimit },
            ["description"] = "Call the local DevCraft API. DevCraft adds the bearer token. Returns the HTTP status and the response body. Ask the operator before changing settings or agents, deleting anything, or starting, stopping or approving automation.",
            ["inputSchema"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["method"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray(Methods.Select(x => (JsonNode)x).ToArray()), ["description"] = "HTTP method; GET by default." },
                    ["path"] = new JsonObject { ["type"] = "string", ["description"] = "The API path with any query string, such as /api/workitems or /api/sa-log?contains=release. A full http://127.0.0.1 URL to the DevCraft API also works." },
                    ["body"] = new JsonObject { ["description"] = "The JSON request body for POST, PUT and PATCH." },
                },
                ["required"] = new JsonArray("path"),
            },
        },
        new JsonObject
        {
            ["name"] = ReferenceTool,
            ["description"] = "The DevCraft API reference: every endpoint, query parameters, examples and which operations need the operator's approval.",
            ["inputSchema"] = new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() },
        },
    ];

    private async Task<JsonObject> CallAsync(JsonObject? parameters, CancellationToken cancellationToken)
    {
        var name = parameters?["name"] is JsonValue n && n.TryGetValue<string>(out var tool) ? tool : null;
        var arguments = parameters?["arguments"] as JsonObject ?? [];
        return name switch
        {
            RequestTool => await RequestAsync(arguments, cancellationToken),
            ReferenceTool => Reference(),
            _ => ToolResult($"Unknown tool: {name}. Use {RequestTool} or {ReferenceTool}.", isError: true),
        };
    }

    private JsonObject Reference()
    {
        try
        {
            return ToolResult(File.ReadAllText(options.ApiReferencePath), isError: false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ToolResult($"Cannot read the API reference at {options.ApiReferencePath}: {exception.Message}. Is the DevCraft service installed and running?", isError: true);
        }
    }

    private async Task<JsonObject> RequestAsync(JsonObject arguments, CancellationToken cancellationToken)
    {
        var method = (arguments["method"] is JsonValue mv && mv.TryGetValue<string>(out var given) ? given : "GET").Trim().ToUpperInvariant();
        if (!Methods.Contains(method))
        {
            return ToolResult($"Unsupported method {method}. Use one of {string.Join(", ", Methods)}.", isError: true);
        }

        var path = arguments["path"] is JsonValue pv && pv.TryGetValue<string>(out var p) ? p.Trim() : "";
        var target = Target(path);
        if (target is null)
        {
            return ToolResult($"The path must be a DevCraft API path starting with /api/, such as /api/workitems. Got: {path}", isError: true);
        }

        HttpContent? content = null;
        if (arguments["body"] is { } body && method is not ("GET" or "DELETE"))
        {
            var json = body is JsonValue bv && bv.TryGetValue<string>(out var raw) ? raw : body.ToJsonString();
            content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        var response = await _connection.SendAsync(new HttpMethod(method), target.PathAndQuery, content, authorize: true, cancellationToken);
        if (response.StatusCode is not { } status)
        {
            return response.Failure == Api.ApiFailure.Timeout
                ? ToolResult($"The DevCraft API did not answer {method} {path} within {_connection.Timeout.TotalSeconds:0} seconds.", isError: true)
                : ToolResult(response.FailureMessage ?? "The DevCraft service did not answer.", isError: true);
        }

        var text = $"HTTP {status} {response.ReasonPhrase}\n\n{response.Body}";
        var size = Encoding.UTF8.GetByteCount(text);
        if (size > options.MaxResponseBytes)
        {
            return await TooLargeAsync(method, target.AbsolutePath, status, size);
        }

        return ToolResult(text, isError: status >= 400);
    }

    /// <summary>
    /// The one answer to an oversized response (WI-8 TASK-601 to TASK-603): a small JSON error with sizes and narrower
    /// requests, and one diagnostic line on stderr. No part of the body, no query value and no token is in either.
    /// </summary>
    private async Task<JsonObject> TooLargeAsync(string method, string path, int status, int size)
    {
        var error = new JsonObject
        {
            ["error"] = ResponseTooLarge,
            ["status"] = status,
            ["method"] = method,
            ["path"] = path,
            ["size"] = size,
            ["limit"] = options.MaxResponseBytes,
            ["unit"] = FeatureReads.ResponseBudget.Unit,
            ["suggestions"] = new JsonArray(Suggestions(path).Select(x => (JsonNode)x).ToArray()),
        };
        await (diagnostics ?? Console.Error).WriteLineAsync(
            $"devcraft mcp: {ResponseTooLarge}: {method} {path} -> HTTP {status}, {size} bytes over the {options.MaxResponseBytes}-byte limit");
        return ToolResult(error.ToJsonString(Wire), isError: true);
    }

    /// <summary>For a Feature path, that Feature's bounded reads; otherwise a hint to narrow the request.</summary>
    private static IEnumerable<string> Suggestions(string path)
    {
        var match = FeaturePath().Match(path);
        if (!match.Success || !Guid.TryParse(match.Groups[1].Value, out var featureId))
        {
            return [$"Narrow the request with query parameters (paging, filters), or read `{ReferenceTool}` for a smaller endpoint."];
        }

        return
        [
            $"GET {FeatureReads.FeatureReadRoutes.Bootstrap(featureId)}?runId=<your run> for the bounded starting point and manifest",
            $"GET {FeatureReads.FeatureReadRoutes.Handoff(featureId)}?runId=<your run> for the entries this run must process",
            $"GET {FeatureReads.FeatureReadRoutes.Logs(featureId)} for the newest-first log index (follow nextCursor)",
            $"GET {FeatureReads.FeatureReadRoutes.Logs(featureId)}/<logId> for one entry in full (follow nextOffset)",
            $"GET {FeatureReads.FeatureReadRoutes.Prefix}/{featureId}/resources/<kind>/<id> for a doc or other manifest resource",
        ];
    }

    [System.Text.RegularExpressions.GeneratedRegex("^/api/features/([0-9a-fA-F-]{36})(?:/|$)")]
    private static partial System.Text.RegularExpressions.Regex FeaturePath();

    /// <summary>The request URI for an API path, or a full URL on the API's own origin; anything else is refused.</summary>
    private Uri? Target(string path)
    {
        var baseUri = new Uri(options.ApiBaseUrl.TrimEnd('/') + "/");
        if (Uri.TryCreate(path, UriKind.Absolute, out var absolute) && absolute.Scheme is "http" or "https")
        {
            if (!string.Equals(absolute.GetLeftPart(UriPartial.Authority), baseUri.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            path = absolute.PathAndQuery;
        }

        if (!path.StartsWith("/api/", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal) || path.Contains("..", StringComparison.Ordinal))
        {
            return null;
        }

        return new Uri(baseUri, path);
    }

    private static JsonObject ToolResult(string text, bool isError) => new()
    {
        ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }),
        ["isError"] = isError,
    };

    /// <summary>Readable JSON on the wire: quotes and backticks are not escaped as \u sequences.</summary>
    private static readonly JsonSerializerOptions Wire = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static string Result(JsonNode id, JsonNode result) =>
        new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result }.ToJsonString(Wire);

    private static string Error(JsonNode? id, int code, string message) =>
        new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["error"] = new JsonObject { ["code"] = code, ["message"] = message } }.ToJsonString(Wire);

    /// <summary>Runs the server on stdin and stdout until stdin closes.</summary>
    public static async Task<int> RunStdioAsync(IReadOnlyList<string> args)
    {
        var options = McpServerOptions.From(args, () => AppConfigStore.Load(DataFolders.AppConfigPath()));
        if (options.ConfigError is { } configError)
        {
            // stdout carries JSON-RPC only; the reason goes to stderr, which MCP clients keep as the server log.
            await Console.Error.WriteLineAsync($"devcraft mcp: {configError}");
        }

        if (options.ArgumentError is { } argumentError)
        {
            await Console.Error.WriteLineAsync($"devcraft mcp: {argumentError}");
        }

        var server = new DevCraftMcpServer(options);
        var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = false, NewLine = "\n" };
        await server.RunAsync(input, output);
        return 0;
    }
}

/// <summary>
/// How DevCraft hands its MCP server to the agents it launches: the command and arguments that start it, and a Claude
/// Code <c>--mcp-config</c> file. Claude Code and Codex get it; other systems keep using the curl fallback.
/// </summary>
public sealed record McpLaunch(string Command, IReadOnlyList<string> Arguments, string ClaudeConfigFile)
{
    /// <summary>The command that starts this process's own <c>mcp</c> mode, also when run as <c>dotnet app.dll</c>.</summary>
    public static (string Command, string[] Arguments) Self()
    {
        var process = Environment.ProcessPath ?? "devcraft-service";
        if (string.Equals(Path.GetFileNameWithoutExtension(process), "dotnet", StringComparison.OrdinalIgnoreCase)
            && System.Reflection.Assembly.GetEntryAssembly()?.Location is { Length: > 0 } dll)
        {
            return (process, [dll, "mcp"]);
        }

        return (process, ["mcp"]);
    }

    /// <summary>The MCP client configuration for this server, in the <c>mcpServers</c> shape most clients read.</summary>
    public static string ConfigJson(string command, IReadOnlyList<string> arguments) =>
        new JsonObject
        {
            ["mcpServers"] = new JsonObject
            {
                [DevCraftMcpServer.ServerName] = new JsonObject
                {
                    ["command"] = command,
                    ["args"] = new JsonArray(arguments.Select(a => (JsonNode)a).ToArray()),
                },
            },
        }.ToJsonString(new JsonSerializerOptions { WriteIndented = true });

    /// <summary>
    /// Codex's per-tool output limit for <c>devcraft_request</c>, in tokens (WI-8 TASK-606). Codex otherwise cuts the middle
    /// of results over about 48 KB without saying so; this covers the whole <see cref="DevCraftMcpServer.BodyLimit"/>.
    /// Verified against codex-cli 0.154.0, which parses <c>mcp_servers.&lt;server&gt;.tools.&lt;tool&gt;.output_token_limit</c>
    /// as a nonzero integer.
    /// </summary>
    public const int CodexOutputTokenLimit = 60_000;

    private static string CodexToolKey => $"mcp_servers.{DevCraftMcpServer.ServerName}.tools.{DevCraftMcpServer.RequestTool}";

    /// <summary>The same server as a Codex <c>config.toml</c> table, with the output limit for its request tool.</summary>
    public static string CodexToml(string command, IReadOnlyList<string> arguments) =>
        $"[mcp_servers.{DevCraftMcpServer.ServerName}]\ncommand = {JsonSerializer.Serialize(command)}\nargs = {JsonSerializer.Serialize(arguments)}\n"
        + $"\n[{CodexToolKey}]\noutput_token_limit = {CodexOutputTokenLimit}\n";

    /// <summary>Writes the Claude Code config file under the data folder and returns the launch description.</summary>
    public static McpLaunch Write(string dataFolder, string command, IReadOnlyList<string> arguments)
    {
        var folder = Path.Combine(dataFolder, "mcp");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, "devcraft-mcp.json");
        var json = ConfigJson(command, arguments);
        if (!File.Exists(file) || File.ReadAllText(file) != json)
        {
            File.WriteAllText(file, json);
        }

        return new McpLaunch(command, arguments, file);
    }

    /// <summary>
    /// The arguments that give an agent system the DevCraft MCP server, placed right after the executable; empty for
    /// systems DevCraft does not know how to configure.
    /// </summary>
    public string AgentArguments(Domain.AgentSystem system, IShellRunner shell)
    {
        var executable = Path.GetFileNameWithoutExtension(system.Executable);
        if (string.Equals(executable, "claude", StringComparison.OrdinalIgnoreCase))
        {
            // --mcp-config takes several values, so an option must follow it; the system's own arguments always do.
            return $"--mcp-config {shell.Quote(ClaudeConfigFile)}";
        }

        if (string.Equals(executable, "codex", StringComparison.OrdinalIgnoreCase))
        {
            var args = JsonSerializer.Serialize(Arguments);
            return $"-c {shell.Quote($"mcp_servers.{DevCraftMcpServer.ServerName}.command={JsonSerializer.Serialize(Command)}")} "
                   + $"-c {shell.Quote($"mcp_servers.{DevCraftMcpServer.ServerName}.args={args}")} "
                   + $"-c {shell.Quote($"{CodexToolKey}.output_token_limit={CodexOutputTokenLimit}")}";
        }

        return "";
    }
}
