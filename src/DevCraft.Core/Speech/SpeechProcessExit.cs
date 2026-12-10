namespace DevCraft.Core.Speech;

/// <summary>How a speech process ended.</summary>
public sealed record SpeechProcessExit(int ExitCode, string StandardError = "");
