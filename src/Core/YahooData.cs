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
    private readonly SemaphoreSlim _slots = new(2);

    public YahooData(HttpClient http, string cacheDir)
    {
        _http = http;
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

    public async Task<PriceHistory> GetPricesAsync(string symbol, CancellationToken ct = default)
    {
        var json = await FetchAsync(symbol, "preus", TimeSpan.FromHours(1),
            $"{Host}/v8/finance/chart/{Uri.EscapeDataString(symbol)}?range=10y&interval=1d&events=div%2Csplit",
            text => ParsePrices(symbol, text).Bars.Count > 0, ct);
        return ParsePrices(symbol, json);
    }

    public async Task<Fundamentals> GetFundamentalsAsync(string symbol, CancellationToken ct = default)
    {
        var from = DateTimeOffset.UtcNow.AddYears(-6).ToUnixTimeSeconds();
        var to = DateTimeOffset.UtcNow.AddDays(1).ToUnixTimeSeconds();
        var s = Uri.EscapeDataString(symbol);
        var json = await FetchAsync(symbol, "comptes", TimeSpan.FromDays(1),
            $"{Host}/ws/fundamentals-timeseries/v1/finance/timeseries/{s}?symbol={s}" +
            $"&type={string.Join(',', Types)}&period1={from}&period2={to}",
            text => { ParseFundamentals(symbol, text); return true; }, ct);
        return ParseFundamentals(symbol, json);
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

    private async Task<string> FetchAsync(string symbol, string kind, TimeSpan maxAge, string url, Func<string, bool> isValid, CancellationToken ct)
    {
        var safe = string.Concat(symbol.Select(c => char.IsLetterOrDigit(c) || c is '-' or '.' ? c : '_'));
        var path = Path.Combine(_cacheDir, $"{safe}.{kind}.json");
        if (File.Exists(path) && DateTime.UtcNow - File.GetLastWriteTimeUtc(path) < maxAge)
        {
            var cached = await File.ReadAllTextAsync(path, ct);
            try { if (isValid(cached)) return cached; } catch (DataException) { /* memòria cau malmesa: es torna a baixar */ }
        }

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
                var text = await response.Content.ReadAsStringAsync(ct);
                if (isValid(text)) await File.WriteAllTextAsync(path, text, ct);
                return text;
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
