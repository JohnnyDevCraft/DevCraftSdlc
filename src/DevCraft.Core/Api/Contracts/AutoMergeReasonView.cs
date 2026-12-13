namespace DevCraft.Core.Api.Contracts;

/// <summary>One reason of a Feature's automatic merge status, in order of importance (WI-145 R7).</summary>
public sealed record AutoMergeReasonView(string Code, string Text);
