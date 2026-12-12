namespace DevCraft.Core.Automation;

/// <summary>Whether a copy stands clean on the wanted commit, and if not, why (WI-145 R12).</summary>
public sealed record GitPrepareResult(bool Ok, string Detail);
