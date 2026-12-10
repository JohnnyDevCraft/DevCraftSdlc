namespace DevCraft.Core.Speech;

/// <summary>
/// One speech process: an explicit file name and argument list, and the text only as data, on stdin or in an environment
/// variable, never on a command line or in a script (WI-140 R7.3).
/// </summary>
public sealed record SpeechProcessRequest(
    string FileName,
    IReadOnlyList<string> Arguments,
    string? StdinText = null,
    IReadOnlyDictionary<string, string>? Environment = null);
