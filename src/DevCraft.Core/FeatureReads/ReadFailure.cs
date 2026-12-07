namespace DevCraft.Core.FeatureReads;

/// <summary>Why a bounded read failed: the target is not found (404) or the request is invalid (400).</summary>
public enum ReadFailure
{
    None,
    NotFound,
    Invalid,
}
