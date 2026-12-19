using System.Text.Json;
using EduHub.Api.Weather;
using Microsoft.AspNetCore.Mvc;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace EduHub.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class WeatherController(WeatherClient client) : ControllerBase
{
    // TODO(ch3b-T4): call client.GetCurrentAsync(lat, lon, ct) and return Ok(weather.Current), and turn failures into
    //   Problem Details (Problem(title: ..., detail: ..., statusCode: ...)) in this order:
    //     catch (TimeoutRejectedException)   -> 504  (Polly.Timeout: too slow even after the retries)
    //     catch (BrokenCircuitException)     -> 503  (Polly.CircuitBreaker: the circuit is open, nothing was sent)
    //     catch (HttpRequestException)       -> 502  (4xx, 5xx, no connection)
    //     catch (System.Text.Json.JsonException) -> 502  (unreadable body)
    //   A null result is also 502. Add [ProducesResponseType] for 200, 502, 503 and 504.
    /// <summary>Current weather (default: Cao Lãnh). Calls the external weather API through the resilient typed client.</summary>
    [HttpGet]
    [ProducesResponseType<CurrentWeather>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status502BadGateway)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status504GatewayTimeout)]
    public async Task<IActionResult> Get(double lat = 10.46, double lon = 105.63, CancellationToken ct = default)
    {
        try
        {
            var weather = await client.GetCurrentAsync(lat, lon, ct);
            return weather is null
                ? Problem(title: "Bad Gateway", detail: "The weather API returned an empty body.", statusCode: StatusCodes.Status502BadGateway)
                : Ok(weather.Current);
        }
        catch (TimeoutRejectedException)
        {
            return Problem(title: "Gateway Timeout", detail: "The weather API is too slow.", statusCode: StatusCodes.Status504GatewayTimeout);
        }
        catch (BrokenCircuitException)
        {
            return Problem(title: "Service Unavailable", detail: "The weather API is temporarily suspended.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        catch (HttpRequestException ex)
        {
            return Problem(title: "Bad Gateway", detail: $"The weather API failed ({(int?)ex.StatusCode ?? 0}).", statusCode: StatusCodes.Status502BadGateway);
        }
        catch (JsonException)
        {
            return Problem(title: "Bad Gateway", detail: "The weather API returned unreadable data.", statusCode: StatusCodes.Status502BadGateway);
        }
    }
}
