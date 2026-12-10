using DevCraft.Core.Workflow;

namespace DevCraft.Core.Announce;

/// <summary>A Feature in an utterance: its name and what happens next, from the shared evaluator (WI-140 R6.1).</summary>
public sealed record AnnouncementFeature(Guid Id, string Name, NextActionResult Next);
