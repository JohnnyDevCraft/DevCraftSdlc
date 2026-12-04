namespace DevCraft.Core.Api.Contracts;

/// <summary><c>POST /api/trello/connect</c>: the Trello page the operator opens to authorize DevCraft.</summary>
public sealed record TrelloConnectResponse(string AuthorizeUrl);
