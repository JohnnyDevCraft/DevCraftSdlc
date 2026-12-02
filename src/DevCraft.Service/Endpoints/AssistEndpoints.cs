using DevCraft.Core.Automation;
using DevCraft.Core.Configuration;
using DevCraft.Core.Data;
using DevCraft.Core.Library;
using DevCraft.Core.Logging;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service.Endpoints;

public sealed record AssistLaunchRequest(
    string? TargetType, Guid? TargetId, string? AgentSystem, string? Model, string? ThinkingLevel, string? Question);

/// <summary>Desktop Agent Instructions (R2), the API reference file (R2.7) and AI Assistance launches (R11).</summary>
public static class AssistEndpoints
{
    public static PreambleContext Preamble(ServiceEnvironment environment) =>
        new(V1LibraryImporter.DefaultProfileFolder(), $"http://127.0.0.1:{environment.Config.Api.Port}", Path.Combine(environment.DataFolder, "api-token"));

    public static void Map(WebApplication app)
    {
        app.MapGet("/api/agent-instructions", (ServiceEnvironment environment, DevCraft.Core.Mcp.McpLaunch mcp) =>
            Results.Ok(new
            {
                text = DevCraftAgentPreamble.DesktopInstructions(Preamble(environment)),
                mcp = new
                {
                    mcp.Command,
                    mcp.Arguments,
                    json = DevCraft.Core.Mcp.McpLaunch.ConfigJson(mcp.Command, mcp.Arguments),
                    codexToml = DevCraft.Core.Mcp.McpLaunch.CodexToml(mcp.Command, mcp.Arguments),
                },
            }));

        app.MapPost("/api/assist/launch", async (AssistLaunchRequest request, ServiceEnvironment environment,
            IDbContextFactory<DevCraftDbContext> factory, IAssistLauncher launcher, IServiceActivityLog log) =>
        {
            if (string.IsNullOrWhiteSpace(request.Question))
            {
                return Results.BadRequest(new { error = "Enter a question for the agent." });
            }

            if (!Enum.TryParse<AssistTargetType>(request.TargetType, ignoreCase: true, out var type))
            {
                return Results.BadRequest(new { error = $"Unknown target type '{request.TargetType}'." });
            }

            await using var db = await factory.CreateDbContextAsync();
            var system = string.IsNullOrWhiteSpace(request.AgentSystem)
                ? null
                : (await db.AgentSystems.AsNoTracking().ToListAsync()).FirstOrDefault(s => string.Equals(s.Name, request.AgentSystem.Trim(), StringComparison.OrdinalIgnoreCase));
            if (system is null)
            {
                return Results.BadRequest(new { error = $"Choose an agent system; '{request.AgentSystem}' is not configured." });
            }

            var preamble = Preamble(environment);
            var context = AssistContextBuilder.Build(db, type, request.TargetId, preamble.ApiBaseUrl, preamble.ProfileFolder);
            if (context is null)
            {
                return Results.BadRequest(new { error = $"The {type} was not found." });
            }

            var launchId = Guid.NewGuid();
            var workingDirectory = AssistWorkingDirectory.Resolve(db, type, request.TargetId, environment.DataFolder, launchId);
            var prompts = Path.Combine(environment.DataFolder, "prompts");
            Directory.CreateDirectory(prompts);
            var promptFile = Path.Combine(prompts, $"assist-{launchId:N}.md");
            await File.WriteAllTextAsync(promptFile, AssistPrompt.Build(DevCraftAgentPreamble.Build(preamble), context.Text, request.Question),
                new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            var model = request.Model?.Trim() ?? "";
            var level = string.IsNullOrWhiteSpace(request.ThinkingLevel) ? null : request.ThinkingLevel.Trim();
            var config = environment.Config;
            config.Assist ??= new AssistSettings();
            config.Assist.LastAgent = new BuiltInAgentSettings { System = system.Name, Model = model, ThinkingLevel = level ?? "" };
            environment.SaveConfig(config);

            var related = new Dictionary<string, string> { ["launchId"] = launchId.ToString(), ["targetType"] = type.ToString() };
            if (request.TargetId is { } targetId)
            {
                related["targetId"] = targetId.ToString();
            }

            var terminal = string.IsNullOrWhiteSpace(config.Terminal.Default) ? "platform default" : config.Terminal.Default;
            var what = $"AI Assistance for {type} '{context.DisplayName}' with {system.Name} {model}{(level is null ? "" : $" ({level})")} in {terminal} terminal, folder {workingDirectory}. Question: {request.Question.Trim()}";
            try
            {
                Directory.CreateDirectory(workingDirectory);
                launcher.Launch(new AgentLaunch(launchId, system, model, level, workingDirectory, promptFile,
                    Path.Combine(environment.DataFolder, "runs", $"assist-{launchId:N}.log"), Interactive: true));
            }
            catch (Exception exception)
            {
                log.Log(Microsoft.Extensions.Logging.LogLevel.Error, "Assist", "launch", $"Failed: {what}. {exception.Message}", exception, related);
                return Results.Json(new { error = $"The agent could not be started: {exception.Message}" }, statusCode: StatusCodes.Status502BadGateway);
            }

            log.Log(Microsoft.Extensions.Logging.LogLevel.Information, "Assist", "launch", $"Launched {what}", relatedIds: related);
            return Results.Ok(new { launched = true, launchId, workingDirectory });
        });
    }

    /// <summary>Rewrites <c>~/.DevCraft/DevCraft-API.md</c> from the mapped endpoints when it changed (R2.7).</summary>
    public static void WriteApiReference(IEnumerable<EndpointDataSource> sources, ServiceEnvironment environment, IServiceActivityLog log)
    {
        try
        {
            var endpoints = sources
                .SelectMany(source => source.Endpoints)
                .OfType<RouteEndpoint>()
                .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["ANY"])
                    .Select(method => new ApiEndpointInfo(method, "/" + (e.RoutePattern.RawText ?? "").TrimStart('/'))))
                .Where(e => e.Route.StartsWith("/api/", StringComparison.Ordinal))
                .ToList();
            var preamble = Preamble(environment);
            if (ApiReferenceWriter.Write(preamble.ProfileFolder, ApiReferenceWriter.Render(preamble.ApiBaseUrl, preamble.TokenFile, endpoints)))
            {
                log.Log(Microsoft.Extensions.Logging.LogLevel.Information, "Service", "api-reference", $"Wrote {preamble.ApiReferencePath} ({endpoints.Count} endpoints).");
            }
        }
        catch (Exception exception)
        {
            log.Log(Microsoft.Extensions.Logging.LogLevel.Warning, "Service", "api-reference", $"Could not write the API reference: {exception.Message}", exception);
        }
    }
}
