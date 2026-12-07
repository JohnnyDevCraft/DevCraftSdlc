namespace DevCraft.Core.FeatureReads;

/// <summary>
/// The outcome of a bounded read. A failure carries a machine-readable <see cref="Error"/> code and a short
/// <see cref="Detail"/>; neither ever contains stored content.
/// </summary>
public sealed record ReadResult<T>(T? Value, ReadFailure Failure, string? Error, string? Detail)
{
    public const string NotFoundError = "not_found";
    public const string InvalidRequest = "invalid_request";

    public static ReadResult<T> Ok(T value) => new(value, ReadFailure.None, null, null);

    public static ReadResult<T> NotFound(string detail) => new(default, ReadFailure.NotFound, NotFoundError, detail);

    public static ReadResult<T> Invalid(string detail, string error = InvalidRequest) => new(default, ReadFailure.Invalid, error, detail);

    /// <summary>The same failure for another value type.</summary>
    public ReadResult<TOther> As<TOther>() => new(default, Failure, Error, Detail);
}
