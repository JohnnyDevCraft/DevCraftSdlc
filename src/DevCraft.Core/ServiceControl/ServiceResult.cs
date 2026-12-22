namespace DevCraft.Core.ServiceControl;

public sealed record ServiceResult(bool Ok, string? Error = null)
{
    public static readonly ServiceResult Success = new(true);

    /// <summary>Leftover service processes found on the way, and how each ended (WI-160 R4).</summary>
    public IReadOnlyList<SweptProcess> Swept { get; init; } = [];

    /// <summary>Something the operator should know although nothing failed.</summary>
    public string? Note { get; init; }

    public static ServiceResult Fail(string error) => new(false, error);

    /// <summary><c>service start</c> never starts the service of another install folder (WI-160 R2a).</summary>
    public static ServiceResult OtherInstall(string executable) =>
        Fail($"The registered DevCraft service belongs to another install ({executable}), so nothing was started. To take it over, run: devcraft service install");

    /// <summary>This result with what an earlier step swept.</summary>
    public ServiceResult After(ServiceResult earlier) => this with { Swept = [.. earlier.Swept, .. Swept] };
}
