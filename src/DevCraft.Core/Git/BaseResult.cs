namespace DevCraft.Core.Git;

/// <summary>A local-only repository's base branch, or why it could not be chosen (WI-143 R6.4).</summary>
public sealed record BaseResult(string? Branch, string? Error)
{
    public static BaseResult Of(string branch) => new(branch, null);

    public static BaseResult Fail(string error) => new(null, error);
}
