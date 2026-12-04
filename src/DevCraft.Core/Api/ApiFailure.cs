namespace DevCraft.Core.Api;

/// <summary>Why a call produced no HTTP response.</summary>
public enum ApiFailure
{
    None,
    TokenUnreadable,
    Unreachable,
    Timeout,
}
