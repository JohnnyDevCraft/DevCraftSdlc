namespace DevCraft.Core.FeatureReads;

/// <summary>What reading a cursor found.</summary>
public enum CursorCheck
{
    Valid,

    /// <summary>Bad shape, bad signature, or issued for another Feature, filter or order.</summary>
    Invalid,

    /// <summary>Signed by a key this process does not hold: issued before a service restart.</summary>
    Expired,
}
