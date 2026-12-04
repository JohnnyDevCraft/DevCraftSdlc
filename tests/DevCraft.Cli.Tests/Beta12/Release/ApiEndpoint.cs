namespace DevCraft.Cli.Tests.Beta12.Release;

/// <summary>
/// An HTTP method and an <c>/api</c> path whose variable segments are written <c>{}</c>, with any query string removed.
/// </summary>
internal sealed record ApiEndpoint(string Method, string Path)
{
    /// <summary>
    /// True when the methods agree and every segment matches; a <c>{}</c> segment on either side matches any one segment.
    /// </summary>
    public bool Matches(ApiEndpoint other)
    {
        if (!string.Equals(Method, other.Method, StringComparison.Ordinal))
        {
            return false;
        }

        string[] mine = Path.Split('/');
        string[] theirs = other.Path.Split('/');
        return mine.Length == theirs.Length
            && mine.Zip(theirs).All(pair => pair.First == "{}" || pair.Second == "{}" || pair.First == pair.Second);
    }

    /// <summary>Replaces <c>{name}</c> segments with <c>{}</c> and drops the query string.</summary>
    public static ApiEndpoint FromInventory(string method, string path)
    {
        int query = path.IndexOf('?', StringComparison.Ordinal);
        string trimmed = query >= 0 ? path[..query] : path;
        string normalized = string.Join('/', trimmed.TrimEnd('/').Split('/')
            .Select(segment => segment.StartsWith('{') && segment.EndsWith('}') ? "{}" : segment));
        return new ApiEndpoint(method, normalized);
    }

    public override string ToString() => $"{Method} {Path}";
}
