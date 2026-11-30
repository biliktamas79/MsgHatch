using System.Net.Http.Headers;
using System.Net.Http.Json;
using ExampleApp.Traffic;
using Microsoft.Extensions.Options;

namespace AdminUiExample.LiveTraffic;

/// <summary>
/// The client of the interval API of <c>ExampleApp</c> (D339), with the token of <see cref="AdminUiExampleOptions.TrafficTokenOrApiToken"/>.
/// </summary>
/// <param name="http">The HTTP client, with the address of <c>ExampleApp</c>.</param>
/// <param name="options">The settings of the example.</param>
public sealed class TrafficApi(HttpClient http, IOptions<AdminUiExampleOptions> options)
{
    /// <summary>Reads the interval of a tenant.</summary>
    /// <param name="tenant">The tenant, or null for the traffic with no tenant.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The interval in seconds, or null when the API refused the call.</returns>
    public async Task<int?> GetIntervalAsync(string? tenant, CancellationToken ct)
    {
        using var response = await http.SendAsync(Request(HttpMethod.Get, tenant, body: null), ct);
        return response.IsSuccessStatusCode ? (await response.Content.ReadFromJsonAsync<TrafficInterval>(ct))?.Seconds : null;
    }

    /// <summary>Sets the interval of a tenant.</summary>
    /// <param name="tenant">The tenant, or null for the traffic with no tenant.</param>
    /// <param name="seconds">The interval in seconds.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>True when the API accepted the interval.</returns>
    public async Task<bool> SetIntervalAsync(string? tenant, int seconds, CancellationToken ct)
    {
        using var response = await http.SendAsync(Request(HttpMethod.Put, tenant, new TrafficInterval(seconds)), ct);
        return response.IsSuccessStatusCode;
    }

    private HttpRequestMessage Request(HttpMethod method, string? tenant, TrafficInterval? body)
    {
        var path = TrafficNames.IntervalRoute.TrimStart('/') + (tenant is null ? string.Empty : $"?tenant={Uri.EscapeDataString(tenant)}");
        var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative)) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.Value.TrafficTokenOrApiToken);
        return request;
    }
}
