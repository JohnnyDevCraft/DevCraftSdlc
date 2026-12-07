namespace DevCraft.Core.Api.Contracts;

/// <summary>The answer to <c>POST /api/manager/connect</c>: the Manager sign-in page for the client to open in the system browser.</summary>
public sealed record ManagerConnectResponse(string AuthorizeUrl);
