namespace DevCraft.Core.ManagerSync;

/// <summary>What one scan found. <see cref="Held"/> is the number held after the scan; <see cref="Released"/> lost their hold.</summary>
public sealed record ManagerScanResult(int Created, int Changed, int Deleted, int Unchanged, int Held, int Released, int Excluded = 0);
