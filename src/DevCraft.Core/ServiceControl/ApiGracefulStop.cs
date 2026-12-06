using System.Net;
using System.Net.Http.Headers;

namespace DevCraft.Core.ServiceControl;

/// <summary>
/// Sends <c>POST /api/service/stop</c> to the local service with the token from the data folder (TASK-064). Any failure
/// (no token, not listening, refused) returns false and the caller falls back to ending the process.
/// </summary>
public sealed class ApiGracefulStop(int port, string dataFolder) : IGracefulStop
{
    public bool Request()
    {
        try
        {
            var tokenFile = Path.Combine(dataFolder, "api-token");
            if (!File.Exists(tokenFile))
            {
                return false;
            }

            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
            using var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{port}/api/service/stop");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", File.ReadAllText(tokenFile).Trim());
            using var response = client.Send(request);
            return response.StatusCode == HttpStatusCode.Accepted;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
