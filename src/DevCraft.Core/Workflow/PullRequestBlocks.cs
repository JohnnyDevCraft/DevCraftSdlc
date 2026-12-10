namespace DevCraft.Core.Workflow;

/// <summary>The block entries the loop writes when a pull request cannot be created (WI-140 R5.9: spoken as the block it is).</summary>
public static class PullRequestBlocks
{
    public const string MissingDossier = "The implementation finished without a pull request title and description.";

    /// <summary>Followed by the error text.</summary>
    public const string CreationFailed = "DevCraft could not create the pull request. ";

    public static bool IsPullRequestBlock(string? content) =>
        content is not null
        && (content.StartsWith(MissingDossier, StringComparison.Ordinal) || content.StartsWith(CreationFailed, StringComparison.Ordinal));
}
