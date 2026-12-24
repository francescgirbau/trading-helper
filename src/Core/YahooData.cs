using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text.Json;

namespace TradingHelper.Core;

/// <summary>
/// Llegeix preus i comptes de Yahoo Finance. No és una API oficial: pot canviar o limitar peticions,
/// per això tota la resta del programa depèn només de <see cref="IMarketData"/>.
/// </summary>
public sealed class YahooData : IMarketData
{
    private const string Host = "https://query1.finance.yahoo.com";
    // Yahoo està passant alguns comptes a codis nous (EQ…) i deixa buits els noms antics: es demanen tots dos.
    private static readonly string[] Types =
    [
        "EQ2CG_12M", "annualTotalRevenue", "annualNetIncome", "annualFreeCashFlow", "annualNormalizedEBITDA", "annualTotalDebt",
        "annualCashCashEquivalentsAndShortTermInvestments", "annualStockholdersEquity", "EQAFC_12M", "annualDilutedAverageShares", "EQ4P8_TTM",
    ];

    private readonly HttpClient _http;
    private readonly string _cacheDir;
    private readonly TimeProvider _clock;
    private readonly SemaphoreSlim _slots = new(2);
    // Moltes idees demanen alhora el mateix índex: una sola petició val per a totes.
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _busy = new();

    public YahooData(HttpClient http, string cacheDir, TimeProvider? clock = null)
    {
        _http = http;
        _clock = clock ?? TimeProvider.System;
        _cacheDir = cacheDir;
        Directory.CreateDirectory(cacheDir);
    }

    public static HttpClient CreateHttpClient()
    {
        var http = new HttpClient(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All })
        {
            Timeout = TimeSpan.FromSeconds(20),
        };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
        return http;
    }

    public Task<PriceHistory> GetPricesAsync(string symbol, CancellationToken ct = default)
    {
        var path = PathFor(symbol, "historic");
        return OneAtATime(path, async () =>
        {
            var stored = await StoredPrices.LoadAsync(path, ct);
            var now = _clock.GetUtcNow();
            if (stored is not null && now < stored.FreshUntil) return stored.ToHistory(symbol);
            try
            {
                var fullFetched = now;
                PriceHistory? prices = null;
                var json = "";
                // Un cop al mes es baixa tot, per si Yahoo ha corregit algun preu antic.
                if (stored is not null && now - stored.FullFetched < TimeSpan.FromDays(30))
                {
                    json = await DownloadAsync(symbol, PricesUrl(symbol, "1mo"), ct);
                    prices = PriceMerge.Append(stored.ToHistory(symbol), ParsePrices(symbol, json));
                    fullFetched = stored.FullFetched;
                }
                if (prices is null)
                {
                    json = await DownloadAsync(symbol, PricesUrl(symbol, "10y"), ct);
                    prices = ParsePrices(symbol, json);
                    fullFetched = now;
                }
                var session = ParseSession(json);
                var until = session?.FreshUntil(now) ?? now.AddHours(1);
                // Si Yahoo no diu l'horari, no podem donar l'últim preu per definitiu.
                prices = prices with { LastBarMayChange = session?.IsLive(now) ?? true };
                await SaveAsync(path, JsonSerializer.Serialize(StoredPrices.From(prices, now, until, fullFetched), CacheJson.Default.StoredPrices), ct);
                File.Delete(PathFor(symbol, "preus")); // el fitxer de les versions anteriors
                return prices;
            }
            catch (DataException) when (stored is not null) { return stored.ToHistory(symbol) with { SavedAt = stored.Fetched }; }
        }, ct);
    }

    public Task<Fundamentals> GetFundamentalsAsync(string symbol, CancellationToken ct = default)
    {
        var path = PathFor(symbol, "comptes");
        return OneAtATime(path, async () =>
        {
            var now = _clock.GetUtcNow();
            Fundamentals? stored = null;
            DateTimeOffset saved = default;
            if (File.Exists(path))
            {
                saved = File.GetLastWriteTimeUtc(path);
                try { stored = ParseFundamentals(symbol, await File.ReadAllTextAsync(path, ct)); } catch (DataException) { /* fitxer malmès: es torna a baixar */ }
                // Els comptes només canvien quan l'empresa publica resultats, un cop cada tres mesos.
                if (stored is not null && now - saved < TimeSpan.FromDays(3)) return stored;
            }
            try
            {
                var s = Uri.EscapeDataString(symbol);
                var json = await DownloadAsync(symbol, $"{Host}/ws/fundamentals-timeseries/v1/finance/timeseries/{s}?symbol={s}" +
                    $"&type={string.Join(',', Types)}&period1={now.AddYears(-6).ToUnixTimeSeconds()}&period2={now.AddDays(1).ToUnixTimeSeconds()}", ct);
                var fresh = ParseFundamentals(symbol, json);
                await SaveAsync(path, json, ct);
                return fresh;
            }
            catch (DataException) when (stored is not null) { return stored with { SavedAt = saved }; }
        }, ct);
    }

    private static string PricesUrl(string symbol, string range) =>
        $"{Host}/v8/finance/chart/{Uri.EscapeDataString(symbol)}?range={range}&interval=1d&events=div%2Csplit";

    private string PathFor(string symbol, string kind) =>
        Path.Combine(_cacheDir, $"{string.Concat(symbol.Select(c => char.IsLetterOrDigit(c) || c is '-' or '.' ? c : '_'))}.{kind}.json");

    private async Task<T> OneAtATime<T>(string path, Func<Task<T>> work, CancellationToken ct)
    {
        var turn = _busy.GetOrAdd(path, _ => new(1));
        await turn.WaitAsync(ct);
        try { return await work(); }
        finally { turn.Release(); }
    }

    /// <summary>Escriu a part i després canvia el nom, perquè un tall a mig escriure no faci malbé el que ja hi havia.</summary>
    private static async Task SaveAsync(string path, string text, CancellationToken ct)
    {
        try
        {
            await File.WriteAllTextAsync(path + ".tmp", text, ct);
            File.Move(path + ".tmp", path, true);
        }
        catch (IOException) { /* sense espai o amb el fitxer ocupat: les dades serveixen igual, només que no queden desades */ }
    }

    /// <summary>L'horari de la sessió d'avui o, si encara no ha obert, de la següent.</summary>
    internal static Session? ParseSession(string json)
    {
        using var doc = Parse(json);
        var meta = doc.RootElement.GetProperty("chart").GetProperty("result")[0].GetProperty("meta");
        if (!meta.TryGetProperty("currentTradingPeriod", out var p) || !p.TryGetProperty("regular", out var r)) return null;
        return new(DateTimeOffset.FromUnixTimeSeconds(r.GetProperty("start").GetInt64()), DateTimeOffset.FromUnixTimeSeconds(r.GetProperty("end").GetInt64()),
            TimeSpan.FromSeconds(r.GetProperty("gmtoffset").GetInt64()));
    }

    public static PriceHistory ParsePrices(string symbol, string json)
    {
        using var doc = Parse(json);
        var chart = doc.RootElement.GetProperty("chart");
        if (!chart.TryGetProperty("result", out var results) || results.ValueKind != JsonValueKind.Array || results.GetArrayLength() == 0)
            throw new DataException($"No he trobat cap acció amb el símbol «{symbol}».");

        var r = results[0];
        var meta = r.GetProperty("meta");
        var bars = new List<Bar>();
        if (r.TryGetProperty("timestamp", out var stamps))
        {
            var offset = meta.TryGetProperty("gmtoffset", out var g) ? g.GetInt64() : 0;
            var indicators = r.GetProperty("indicators");
            var quote = indicators.GetProperty("quote")[0];
            var closes = quote.GetProperty("close");
            double At(string name, int i) => quote.TryGetProperty(name, out var v) && Number(v[i]) is { } n ? n : 0;
            var adjusted = indicators.TryGetProperty("adjclose", out var a) && a.GetArrayLength() > 0
                && a[0].TryGetProperty("adjclose", out var values) ? values : closes;
            for (var i = 0; i < stamps.GetArrayLength(); i++)
            {
                // Els dies sense negociació arriben com a null.
                if (Number(closes[i]) is not { } close || Number(adjusted[i]) is not { } adj || close <= 0 || adj <= 0) continue;
                var date = DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeSeconds(stamps[i].GetInt64() + offset).UtcDateTime);
                var bar = new Bar(date, close, adj, At("high", i), At("low", i), At("open", i), At("volume", i));
                // La sessió en curs pot venir repetida: ens quedem amb l'última.
                if (bars.Count > 0 && bars[^1].Date == date) bars[^1] = bar; else bars.Add(bar);
            }
        }
        if (bars.Count == 0) throw new DataException($"«{symbol}» no té preus històrics disponibles.");
        return new PriceHistory(symbol, Text(meta, "longName") ?? Text(meta, "shortName") ?? symbol, Text(meta, "currency") ?? "", bars);
    }

    public static Fundamentals ParseFundamentals(string symbol, string json)
    {
        using var doc = Parse(json);
        if (!doc.RootElement.TryGetProperty("timeseries", out var ts) || !ts.TryGetProperty("result", out var results)
            || results.ValueKind != JsonValueKind.Array)
            throw new DataException($"No hi ha comptes disponibles per a «{symbol}».");

        var years = new SortedDictionary<DateOnly, YearFigures>();
        string currency = "";
        double? eps = null;
        DateOnly? epsDate = null;
        var epsCurrency = "";
        foreach (var series in results.EnumerateArray())
            foreach (var prop in series.EnumerateObject())
            {
                if (prop.Name is "meta" or "timestamp" || prop.Value.ValueKind != JsonValueKind.Array) continue;
                foreach (var point in prop.Value.EnumerateArray())
                {
                    if (point.ValueKind != JsonValueKind.Object || Text(point, "asOfDate") is not { } d
                        || !DateOnly.TryParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                        || !(point.TryGetProperty("reportedValue", out var rv) || point.TryGetProperty("restatedValue", out rv)) || !rv.TryGetProperty("raw", out var raw)
                        || Number(raw) is not { } value) continue;

                    if (prop.Name == "EQ4P8_TTM")
                    {
                        if (epsDate is null || date > epsDate) (eps, epsDate, epsCurrency) = (value, date, Text(point, "currencyCode") ?? "");
                        continue;
                    }
                    if (!years.TryGetValue(date, out var y)) years[date] = y = new YearFigures(date);
                    switch (prop.Name)
                    {
                        case "EQ2CG_12M" or "annualTotalRevenue": y.Revenue = value; currency = Text(point, "currencyCode") ?? currency; break;
                        case "annualNetIncome": y.NetIncome = value; break;
                        case "annualFreeCashFlow": y.FreeCashFlow = value; break;
                        case "annualNormalizedEBITDA": y.Ebitda = value; break;
                        case "annualTotalDebt": y.TotalDebt = value; break;
                        case "annualCashCashEquivalentsAndShortTermInvestments": y.Cash = value; break;
                        case "annualStockholdersEquity": y.Equity = value; break;
                        case "EQAFC_12M" or "annualDilutedAverageShares": y.DilutedShares = value; break;
                    }
                }
            }
        return new Fundamentals(symbol, currency, years.Values.ToList(), eps, epsCurrency);
    }

    private async Task<string> DownloadAsync(string symbol, string url, CancellationToken ct)
    {
        await _slots.WaitAsync(ct);
        try
        {
            for (var attempt = 0; ; attempt++)
            {
                using var response = await _http.GetAsync(url, ct);
                if (response.StatusCode == HttpStatusCode.NotFound)
                    throw new DataException($"No he trobat cap acció amb el símbol «{symbol}».");
                if (response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500)
                {
                    if (attempt >= 2)
                        throw new DataException("Yahoo Finance ha limitat les peticions. Espera uns minuts i torna-ho a provar.");
                    await Task.Delay(TimeSpan.FromSeconds(2 << attempt), ct);
                    continue;
                }
                if (!response.IsSuccessStatusCode)
                    throw new DataException($"Yahoo Finance ha respost amb un error ({(int)response.StatusCode}).");
                return await response.Content.ReadAsStringAsync(ct);
            }
        }
        catch (HttpRequestException e)
        {
            throw new DataException("No puc connectar amb Yahoo Finance. Comprova la connexió a internet.", e);
        }
        catch (TaskCanceledException e) when (!ct.IsCancellationRequested)
        {
            throw new DataException("Yahoo Finance triga massa a respondre. Torna-ho a provar.", e);
        }
        finally { _slots.Release(); }
    }

    private static JsonDocument Parse(string json)
    {
        try { return JsonDocument.Parse(json); }
        catch (JsonException e) { throw new DataException("Yahoo Finance ha enviat una resposta que no s'entén.", e); }
    }

    private static double? Number(JsonElement e) => e.ValueKind == JsonValueKind.Number ? e.GetDouble() : null;
    private static string? Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
