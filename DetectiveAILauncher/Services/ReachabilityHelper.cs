using System.Net.Http;

namespace DetectiveAILauncher.Services;

/// <summary>
/// Validates that Caddy is listening and WebUI is reachable via HTTPS locally (cert validation bypass only for this test).
/// </summary>
public class ReachabilityHelper
{
    private readonly AppSettings _settings;

    public ReachabilityHelper(AppSettings settings)
    {
        _settings = settings;
    }

    /// <summary>
    /// Runs a quick reachability test: port 443 listening, then GET https://127.0.0.1/ with cert validation disabled.
    /// Returns (success, reason).
    /// </summary>
    public (bool Success, string Reason) TestLanUrl()
    {
        if (!NetworkInfo.IsPortListening(_settings.HttpsPort, "127.0.0.1"))
            return (false, "Port " + _settings.HttpsPort + " is not listening. Start Caddy first.");

        try
        {
            using var handler = new HttpClientHandler
            {
                ServerCertificateCustomValidationCallback = (_, _, _, _) => true
            };
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(5) };
            var url = "https://127.0.0.1:" + _settings.HttpsPort + "/";
            var response = client.GetAsync(url).GetAwaiter().GetResult();
            if (response.IsSuccessStatusCode)
                return (true, "PASS: Caddy is listening and WebUI is reachable via HTTPS at " + url);
            return (false, "FAIL: GET " + url + " returned HTTP " + (int)response.StatusCode);
        }
        catch (Exception ex)
        {
            return (false, "FAIL: " + ex.Message);
        }
    }
}
