namespace DevCraft.Core.Speech;

/// <summary>One thing to say. A Test Announcement plays while Announce is off and survives disabling (WI-140 R8.3, R8.4).</summary>
public sealed record Utterance(string Text, bool IsTest = false);
