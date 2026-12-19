using System.Net.Http.Json;

namespace EduHub.Api.Weather;

/// <summary>Typed client for the weather API. The HttpClient comes from IHttpClientFactory (see Program.cs).</summary>
public class WeatherClient(HttpClient http)
{
    private const string Fields = "current=temperature_2m,wind_speed_10m";

    // TODO(ch3b-T4): GET "v1/forecast?latitude={lat}&longitude={lon}&current=temperature_2m,wind_speed_10m" and return the
    //   deserialized WeatherResponse (http.GetFromJsonAsync<WeatherResponse>(url, ct)).
    //   Build the URL with FormattableString.Invariant(...): on a Vietnamese machine 10.46 would otherwise become "10,46".
    //   Do not catch exceptions here: the controller maps them to 502/503/504.
    public async Task<WeatherResponse?> GetCurrentAsync(double lat, double lon, CancellationToken ct = default)
    {
        var url = FormattableString.Invariant($"v1/forecast?latitude={lat}&longitude={lon}&{Fields}");
        return await http.GetFromJsonAsync<WeatherResponse>(url, ct);
    }
}
