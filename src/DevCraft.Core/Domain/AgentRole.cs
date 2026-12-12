namespace DevCraft.Core.Domain;

/// <summary>What a global or project Agent is for (WI-145 R31). Every Agent made before schema 15 is a step agent.</summary>
public enum AgentRole
{
    /// <summary>Works on one Feature status.</summary>
    Step,

    /// <summary>Runs Build &amp; Test for a local-only Feature after its reviews; never selected for a step.</summary>
    BuildTest,
}
