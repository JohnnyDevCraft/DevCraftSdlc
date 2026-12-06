namespace DevCraft.Core.ManagerSync.Connection;

/// <summary>The static pages the callback listener returns to the browser. They never contain the code, the state or any token.</summary>
public static class ManagerCallbackPage
{
    public const string ContentType = "text/html; charset=utf-8";

    /// <summary>Nothing may load or run on these pages.</summary>
    public const string ContentSecurityPolicy = "default-src 'none'; style-src 'unsafe-inline'";

    public static string For(ManagerCallbackReply reply) => reply switch
    {
        ManagerCallbackReply.Completed => Page("DevCraft is connected to DevCraft Manager.", "You can close this window."),
        ManagerCallbackReply.Failed => Page("DevCraft could not finish signing in to DevCraft Manager.", "You can close this window and check the Manager status in DevCraft."),
        _ => Page("This sign-in link is not valid.", "You can close this window and select Connect in DevCraft again."),
    };

    private static string Page(string heading, string text) =>
        "<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>DevCraft</title>"
        + "<style>body{font-family:system-ui,sans-serif;margin:4rem auto;max-width:32rem;text-align:center}</style></head>"
        + $"<body><h1>{heading}</h1><p>{text}</p></body></html>";
}
