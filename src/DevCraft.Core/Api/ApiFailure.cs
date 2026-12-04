namespace DevCraft.Core.Api;

/// <summary>Why a call produced no HTTP response.</summary>
public enum ApiFailure
{
    None,
    TokenUnreadable,

    /// <summary>The request never reached the service (connection refused, name not resolved).</summary>
    Unreachable,

    /// <summary>The request was sent but no answer came in time; the service may still be applying it.</summary>
    Timeout,

    /// <summary>The request was sent but the answer was cut off; the service may have applied it.</summary>
    Interrupted,
}
