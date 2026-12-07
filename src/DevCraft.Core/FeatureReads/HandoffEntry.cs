namespace DevCraft.Core.FeatureReads;

/// <summary>An entry the handoff lists, with why and where: after the run started, or before the boundary.</summary>
internal sealed record HandoffEntry(HandoffRow Row, string Reason, bool AfterRunStart, bool BeforeBoundary);
