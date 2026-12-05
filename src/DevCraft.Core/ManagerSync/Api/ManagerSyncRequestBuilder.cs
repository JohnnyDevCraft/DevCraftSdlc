using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace DevCraft.Core.ManagerSync.Api;

/// <summary>
/// Builds every Manager request the same way: <c>Accept: application/json</c>, the bearer token only in the
/// <c>Authorization</c> header, the installation key as a lowercase GUID in <c>X-Installation-Key</c>, never in the URL.
/// </summary>
internal static class ManagerSyncRequestBuilder
{
    public const string InstallationKeyHeader = "X-Installation-Key";

    /// <summary>A Manager API request. <paramref name="sendInstallationKey"/> is false only for register.</summary>
    public static HttpRequestMessage Api(HttpMethod method, ManagerSyncCallContext context, string path, object? body = null, bool sendInstallationKey = true)
    {
        var request = Create(method, new Uri(context.Origin, path));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", context.AccessToken);
        if (sendInstallationKey)
        {
            request.Headers.Add(InstallationKeyHeader, context.InstallationKey.ToString("D"));
        }

        if (body is not null)
        {
            request.Content = Json(JsonSerializer.Serialize(body, body.GetType(), ManagerSyncJson.Options));
        }

        return request;
    }

    /// <summary>An unauthenticated request (discovery).</summary>
    public static HttpRequestMessage Anonymous(HttpMethod method, Uri origin, string path) => Create(method, new Uri(origin, path));

    /// <summary>A token endpoint request: OAuth parameters form-encoded in the body, never in the URL.</summary>
    public static HttpRequestMessage Token(Uri tokenUrl, IEnumerable<KeyValuePair<string, string>> form)
    {
        var request = Create(HttpMethod.Post, tokenUrl);
        request.Content = new FormUrlEncodedContent(form);
        return request;
    }

    public static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");

    private static HttpRequestMessage Create(HttpMethod method, Uri uri)
    {
        var request = new HttpRequestMessage(method, uri);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return request;
    }
}
