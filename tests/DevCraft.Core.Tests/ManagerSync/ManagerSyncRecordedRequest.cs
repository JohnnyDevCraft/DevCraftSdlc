namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>One request as the fake Manager received it.</summary>
public sealed record ManagerSyncRecordedRequest(
    HttpMethod Method,
    Uri Uri,
    IReadOnlyDictionary<string, string> Headers,
    string? ContentType,
    string? Body)
{
    public string? Header(string name) => Headers.TryGetValue(name, out var value) ? value : null;
}
