using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace SmartDesktop.App;

internal sealed record WeatherDay(DateOnly Date, int Code, double Low, double High, int? RainChance);
internal sealed record WeatherForecast(WeatherCity City, DateTimeOffset UpdatedUtc, double Temperature,
    int Code, bool IsDay, WeatherDay[] Days);

internal sealed class DesktopWeather : IDisposable
{
    private const string CacheFile = "widget-weather.json";
    internal const string Attribution = "https://open-meteo.com/en/licence";
    internal static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(30);
    internal static readonly WeatherCity SampleCity = new(1796236, "上海", "中国", 31.22222, 121.45806);
    private readonly DesktopPanelStore _store;
    private readonly bool _mock;
    private readonly HttpClient _http;
    private WeatherForecast[] _cache = [];
    private bool _cacheLoaded;

    internal DesktopWeather(string? root, bool mock, HttpMessageHandler? handler = null)
    {
        _store = new(root);
        _mock = mock;
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
        _http.Timeout = TimeSpan.FromSeconds(10);
        _http.MaxResponseContentBufferSize = 256 * 1024;
    }

    internal async Task<WeatherCity[]> SearchAsync(string query, CancellationToken token)
    {
        if (_mock) return [SampleCity];
        using var json = await GetAsync(
            "https://geocoding-api.open-meteo.com/v1/search?count=8&language=zh&name=" + Uri.EscapeDataString(query), token);
        if (!json.RootElement.TryGetProperty("results", out var results)) return [];
        return results.EnumerateArray().Select(row => new WeatherCity(row.GetProperty("id").GetInt64(),
            row.GetProperty("name").GetString() ?? "",
            string.Join(" · ", new[] { OptionalText(row, "admin1"), OptionalText(row, "country") }
                .OfType<string>().Distinct()), row.GetProperty("latitude").GetDouble(), row.GetProperty("longitude").GetDouble()))
            .Where(city => city.IsValid).Take(8).ToArray();
    }

    internal WeatherForecast? Cached(WeatherCity city)
    {
        LoadCache();
        return _cache.FirstOrDefault(forecast => forecast.City == city);
    }

    private void LoadCache()
    {
        if (_cacheLoaded) return;
        _cacheLoaded = true;
        try
        {
            if (_store.DataRoot is { } root)
            {
                using var file = File.OpenRead(Path.Combine(root, CacheFile));
                if (file.Length <= 48 * 1024)
                    _cache = (JsonSerializer.Deserialize<WeatherForecast[]>(file) ?? []).Where(ValidCacheEntry).Take(8).ToArray();
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { }
    }

    private static bool ValidCacheEntry(WeatherForecast? forecast) =>
        forecast is { City.IsValid: true, Days.Length: > 0 and <= 3 } &&
        double.IsFinite(forecast.Temperature) && forecast.Days.All(day => day is not null &&
            double.IsFinite(day.Low) && double.IsFinite(day.High));

    internal async Task<WeatherForecast> ForecastAsync(WeatherCity city, DateTimeOffset now, CancellationToken token)
    {
        if (_mock) return Sample(city, now);
        var coordinates = FormattableString.Invariant($"latitude={city.Latitude}&longitude={city.Longitude}");
        using var json = await GetAsync("https://api.open-meteo.com/v1/forecast?" + coordinates +
            "&current=temperature_2m,weather_code,is_day&daily=weather_code,temperature_2m_max,temperature_2m_min," +
            "precipitation_probability_max&forecast_days=3&timezone=auto", token);
        var current = json.RootElement.GetProperty("current");
        var daily = json.RootElement.GetProperty("daily");
        var dates = daily.GetProperty("time");
        var codes = daily.GetProperty("weather_code");
        var lows = daily.GetProperty("temperature_2m_min");
        var highs = daily.GetProperty("temperature_2m_max");
        var rain = daily.GetProperty("precipitation_probability_max");
        var count = dates.GetArrayLength();
        if (count is < 1 or > 3 || codes.GetArrayLength() != count || lows.GetArrayLength() != count ||
            highs.GetArrayLength() != count || rain.GetArrayLength() != count)
            throw new JsonException("Invalid forecast length.");
        var days = Enumerable.Range(0, count).Select(i => new WeatherDay(
            DateOnly.ParseExact(dates[i].GetString() ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture),
            codes[i].GetInt32(), lows[i].GetDouble(), highs[i].GetDouble(),
            rain[i].ValueKind == JsonValueKind.Null ? null : rain[i].GetInt32())).ToArray();
        var temperature = current.GetProperty("temperature_2m").GetDouble();
        if (!double.IsFinite(temperature) || days.Any(day => !double.IsFinite(day.Low) || !double.IsFinite(day.High)))
            throw new JsonException("Invalid temperature.");
        return new(city, now, temperature, current.GetProperty("weather_code").GetInt32(),
            current.GetProperty("is_day").GetInt32() == 1, days);
    }

    // Calling card accepts the response before caching it, so a cancelled city cannot replace the current cache.
    internal void Remember(WeatherForecast forecast)
    {
        LoadCache();
        _cache = [forecast, .. _cache.Where(saved => saved.City.Id != forecast.City.Id).Take(7)];
        try { if (!_mock) _store.SaveLocalJson(CacheFile, _cache); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    internal static WeatherForecast Sample(WeatherCity city, DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(now.DateTime);
        return new(city, now, 23, 2, true,
            [new(today, 2, 17, 25, 20), new(today.AddDays(1), 61, 16, 21, 75), new(today.AddDays(2), 0, 17, 24, 5)]);
    }

    internal static string ErrorMessage(Exception error) => error is HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests }
        ? "天气服务请求过多，请稍后再试。" : "暂时无法获取天气，请检查网络后重试。";

    internal static bool IsRequestError(Exception error) => error is HttpRequestException or IOException or JsonException or
        FormatException or KeyNotFoundException or InvalidOperationException or OperationCanceledException;

    private static string? OptionalText(JsonElement row, string name) =>
        row.TryGetProperty(name, out var value) ? value.GetString() : null;

    private async Task<JsonDocument> GetAsync(string address, CancellationToken token)
    {
        var body = await _http.GetByteArrayAsync(address, token);
        return JsonDocument.Parse(body);
    }

    public void Dispose() => _http.Dispose();
}
