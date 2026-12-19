using System.Net.Http.Json;

namespace EduHub.Api.Weather;

/// <summary>Typed client for the weather API. The HttpClient comes from IHttpClientFactory (see Program.cs).</summary>
public class WeatherClient(HttpClient http)
{
    private const string Fields = "current=temperature_2m,wind_speed_10m";

    public async Task<WeatherResponse?> GetCurrentAsync(double lat, double lon, CancellationToken ct = default)
    {
        // Format numbers with the invariant culture: a Vietnamese machine would otherwise produce "10,46".
        var url = FormattableString.Invariant($"v1/forecast?latitude={lat}&longitude={lon}&{Fields}");
        return await http.GetFromJsonAsync<WeatherResponse>(url, ct);   // throws HttpRequestException on 4xx/5xx
    }
}
