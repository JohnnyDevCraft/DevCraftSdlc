using System.Net;
using System.Net.Http.Json;
using DevCraft.Core.Domain;

namespace DevCraft.Service.Tests;

/// <summary>
/// Changing an agent system's executable drops the path the last scan resolved, so runs start the new executable and
/// not the old binary (found by the beta.13 smoke run; recorded in Issues).
/// </summary>
[Collection("Service")]
public class AgentSystemsApiTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public AgentSystemsApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    private Guid Seed(string resolved) => _factory.WithDb(db =>
    {
        var system = new AgentSystem { Name = "Sys " + Guid.NewGuid().ToString("N")[..6], Executable = "claude", ResolvedPath = resolved, InteractiveArguments = "--x", Active = true };
        db.AgentSystems.Add(system);
        db.SaveChanges();
        return system.Id;
    });

    private static object Body(string executable) =>
        new { name = "Sys", executable, arguments = "", interactiveArguments = "--x", modelArg = "", thinkingLevelArg = "", active = true };

    [Fact]
    public async Task Put_NewExecutable_ClearsTheResolvedPath()
    {
        var id = Seed("/home/u/.local/bin/claude");

        var response = await _factory.Authorized().PutAsJsonAsync($"/api/agent-systems/{id}", Body("/opt/other/agent"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null(_factory.WithDb(db => db.AgentSystems.Single(s => s.Id == id).ResolvedPath));
    }

    [Fact]
    public async Task Put_SameExecutable_KeepsTheResolvedPath()
    {
        var id = Seed("/home/u/.local/bin/claude");

        await _factory.Authorized().PutAsJsonAsync($"/api/agent-systems/{id}", Body("claude"));

        Assert.Equal("/home/u/.local/bin/claude", _factory.WithDb(db => db.AgentSystems.Single(s => s.Id == id).ResolvedPath));
    }
}
