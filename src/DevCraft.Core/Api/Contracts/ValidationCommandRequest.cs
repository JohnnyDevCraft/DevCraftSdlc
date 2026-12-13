namespace DevCraft.Core.Api.Contracts;

/// <summary>A command of a Build &amp; Test run: <c>build</c> or <c>test</c>. DevCraft chooses the folder (WI-145 R34).</summary>
public sealed record ValidationCommandRequest(string? Kind, string? Command);
