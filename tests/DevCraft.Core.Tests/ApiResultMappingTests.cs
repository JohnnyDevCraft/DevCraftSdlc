using DevCraft.Core.Api;

namespace DevCraft.Core.Tests;

public sealed class ApiResultMappingTests
{
    [Theory]
    [InlineData(200, "{\"ok\":true}", ApiResultKind.Ok, null)]
    [InlineData(201, "{\"id\":\"x\"}", ApiResultKind.Ok, null)]
    [InlineData(202, "{\"runId\":\"x\"}", ApiResultKind.Ok, null)]
    [InlineData(200, "{\"ok\":true,\"warning\":\"Pushed but not merged.\"}", ApiResultKind.OkWithNote, "Pushed but not merged.")]
    [InlineData(409, "{\"ok\":false,\"warning\":\"Confirm the move.\"}", ApiResultKind.NeedsConfirmation, "Confirm the move.")]
    [InlineData(409, "{\"ok\":false,\"error\":\"The copy is dirty.\"}", ApiResultKind.Refused, "The copy is dirty.")]
    [InlineData(409, "{\"error\":\"Feature not found.\"}", ApiResultKind.NotFound, "Feature not found.")]
    [InlineData(400, "{\"error\":\"A name is required.\"}", ApiResultKind.BadInput, "A name is required.")]
    [InlineData(404, "{\"error\":\"Work Item not found.\"}", ApiResultKind.NotFound, "Work Item not found.")]
    [InlineData(502, "{\"error\":\"Could not open a terminal.\"}", ApiResultKind.LaunchFailed, "Could not open a terminal.")]
    [InlineData(200, "# Markdown export", ApiResultKind.Ok, null)]
    public void StatusAndBodyMapToTheirCase(int status, string body, ApiResultKind kind, string? message)
    {
        var result = ApiResultMapper.Map(new ApiResponse(status, null, body));

        Assert.Equal(kind, result.Kind);
        Assert.Equal(message, result.Message);
        Assert.Equal(status, result.StatusCode);
    }

    [Fact]
    public void UnauthorizedNamesTheDataFolderNotTheToken()
    {
        var result = ApiResultMapper.Map(new ApiResponse(401, "Unauthorized", "{\"error\":\"A bearer token is required.\"}"));

        Assert.Equal(ApiResultKind.Unauthorized, result.Kind);
        Assert.Contains("data folder", result.Message);
    }

    [Fact]
    public void RefusedConnectionIsUnreachable()
    {
        var result = ApiResultMapper.Map(new ApiResponse(null, null, "", ApiFailure.Unreachable, "The DevCraft service is not reachable at http://127.0.0.1:5517."));

        Assert.Equal(ApiResultKind.Unreachable, result.Kind);
        Assert.False(result.IsSuccess);
    }
}
