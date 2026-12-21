using System.Text.Json;

namespace DevCraft.Core.ServiceControl;

/// <summary>Asks over HTTP, without a proxy, for at most two seconds.</summary>
public sealed class HttpServiceHealth(HttpMessageHandler? handler = null) : IServiceHealth
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(2);

    public ServiceHealthAnswer? Read(int port)
    {
        using var client = handler is null
            ? new HttpClient(new SocketsHttpHandler { UseProxy = false })
            : new HttpClient(handler, disposeHandler: false);
        client.Timeout = Limit;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{port}/api/health");
            using var response = client.Send(request);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            using var body = response.Content.ReadAsStream();
            using var json = JsonDocument.Parse(body);
            return json.RootElement.ValueKind == JsonValueKind.Object
                ? new ServiceHealthAnswer(Text(json.RootElement, "version"), Text(json.RootElement, "appConfig"))
                : null;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or IOException or JsonException)
        {
            return null;
        }
    }

    private static string? Text(JsonElement body, string name) =>
        body.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
