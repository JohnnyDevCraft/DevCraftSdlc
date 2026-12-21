namespace DevCraft.Core.ServiceControl;

public sealed record ServiceResult(bool Ok, string? Error = null)
{
    public static readonly ServiceResult Success = new(true);

    public static ServiceResult Fail(string error) => new(false, error);
}
