namespace TradingHelper.Core;

public enum CheckResult { Good, Doubtful, Bad, Unknown }

/// <param name="Why">Explicació curta de què mira la comprovació, per anar aprenent.</param>
public sealed record Check(string Title, string Value, CheckResult Result, string Why);

public sealed record CompanyReport(IReadOnlyList<Check> Checks)
{
    public int Good => Checks.Count(c => c.Result == CheckResult.Good);
    public int Bad => Checks.Count(c => c.Result == CheckResult.Bad);
    public int Known => Checks.Count(c => c.Result != CheckResult.Unknown);
}

public static class Indicators
{
    /// <summary>Volum del dia <paramref name="i"/> respecte de la mitjana de les 50 sessions anteriors. Null si no hi ha dades.</summary>
    public static double? VolumeRatio(IReadOnlyList<Bar> bars, int i)
    {
        var usual = i >= 50 ? bars.Skip(i - 50).Take(50).Average(b => b.Volume) : 0;
        return usual > 0 && bars[i].Volume > 0 ? bars[i].Volume / usual : null;
    }

    public static double? Average(IReadOnlyList<Bar> bars, int end, int length)
    {
        if (end + 1 < length) return null;
        double sum = 0;
        for (var i = end - length + 1; i <= end; i++) sum += bars[i].Adjusted;
        return sum / length;
    }

    /// <summary>Mitjana simple a cada posició; null mentre no hi ha prou valors.</summary>
    public static double?[] Sma(IReadOnlyList<double> values, int length)
    {
        var result = new double?[values.Count];
        double sum = 0;
        for (var i = 0; i < values.Count; i++)
        {
            sum += values[i];
            if (i >= length) sum -= values[i - length];
            if (i >= length - 1) result[i] = sum / length;
        }
        return result;
    }

    /// <summary>Mitjana exponencial a cada posició. Comença amb la mitjana simple dels primers valors.</summary>
    public static double?[] Ema(IReadOnlyList<double> values, int length)
    {
        var result = new double?[values.Count];
        if (values.Count < length) return result;
        var ema = values.Take(length).Average();
        result[length - 1] = ema;
        for (var i = length; i < values.Count; i++) result[i] = ema += (values[i] - ema) * 2 / (length + 1);
        return result;
    }

    /// <summary>Caiguda màxima des d'un màxim anterior, com a número negatiu (-0,35 = -35 %).</summary>
    public static double MaxDrawdown(IEnumerable<double> values)
    {
        double peak = 0, worst = 0;
        foreach (var v in values)
        {
            peak = Math.Max(peak, v);
            worst = Math.Min(worst, v / peak - 1);
        }
        return worst;
    }

    public static double? Change(IReadOnlyList<Bar> bars, int sessions) =>
        bars.Count > sessions ? bars[^1].Adjusted / bars[^(sessions + 1)].Adjusted - 1 : null;

    public static double Annualized(double totalReturn, DateOnly from, DateOnly to)
    {
        var years = (to.DayNumber - from.DayNumber) / 365.25;
        return years <= 0 ? 0 : Math.Pow(1 + totalReturn, 1 / years) - 1;
    }
}

/// <summary>Una mitjana de sessions, amb el valor de cada dia. <see cref="Last"/> és null si l'acció cotitza des de fa massa poc.</summary>
public sealed record MovingAverage(string Name, IReadOnlyList<double?> Values)
{
    public double? Last => Values.Count > 0 ? Values[^1] : null;

    /// <summary>EMA de 21 sessions i simples de 50 i 200, amb els tancaments sense ajustar per dividends, com la majoria de gràfiques.</summary>
    public static IReadOnlyList<MovingAverage> Daily(IReadOnlyList<Bar> bars)
    {
        var closes = bars.Select(b => b.Close).ToList();
        return [new("EMA 21", Indicators.Ema(closes, 21)), new("SMA 50", Indicators.Sma(closes, 50)), new("SMA 200", Indicators.Sma(closes, 200))];
    }
}

public static class CompanyAnalyzer
{
    public static CompanyReport Analyze(PriceHistory prices, Fundamentals? f, bool isFinancial)
    {
        var y = f?.Years.ToList() ?? [];
        return new CompanyReport(
        [
            Growth(y), Margin(y), CashFlow(y, isFinancial), Debt(y, isFinancial), ReturnOnEquity(y),
            Dilution(y), Valuation(prices, f, y), Trend(prices.Bars), Risk(prices.Bars),
        ]);
    }

    private static Check Growth(List<YearFigures> years)
    {
        const string title = "Creixement de vendes", why = "Una empresa que ven més cada any té més marge per pujar de valor. Miro el creixement anual mitjà dels exercicis disponibles.";
        var known = years.Where(y => y.Revenue > 0).ToList();
        if (known.Count < 2) return Missing(title, why);
        var g = Indicators.Annualized(known[^1].Revenue!.Value / known[0].Revenue!.Value - 1, known[0].PeriodEnd, known[^1].PeriodEnd);
        return new(title, $"{Format.Percent(g)} l'any", Grade(g, 0.05, 0), why);
    }

    private static Check Margin(List<YearFigures> years)
    {
        const string title = "Marge net", why = "De cada 100 € que ven, quants li queden de benefici. Negatiu vol dir que perd diners.";
        var y = years.LastOrDefault(y => y.Revenue > 0 && y.NetIncome is not null);
        if (y is null) return Missing(title, why);
        var m = y.NetIncome!.Value / y.Revenue!.Value;
        return new(title, Format.Percent(m), Grade(m, 0.10, 0), why);
    }

    private static Check CashFlow(List<YearFigures> years, bool isFinancial)
    {
        const string title = "Flux de caixa lliure", why = "Els diners reals que queden després de pagar despeses i inversions. És més difícil de maquillar que el benefici.";
        if (isFinancial) return NotForBanks(title, why);
        var known = years.Where(y => y.FreeCashFlow is not null).ToList();
        if (known.Count < 2) return Missing(title, why);
        var positive = known.Count(y => y.FreeCashFlow > 0);
        var result = positive == known.Count ? CheckResult.Good : known[^1].FreeCashFlow > 0 ? CheckResult.Doubtful : CheckResult.Bad;
        return new(title, $"positiu {positive} de {known.Count} anys", result, why);
    }

    private static Check Debt(List<YearFigures> years, bool isFinancial)
    {
        const string title = "Deute", why = "Quants anys de benefici operatiu (EBITDA) caldrien per tornar el deute net. Per sobre de 3 o 4 comença a pesar.";
        if (isFinancial) return NotForBanks(title, why);
        var y = years.LastOrDefault(y => y.TotalDebt is not null && y.Ebitda is not null);
        if (y is null) return Missing(title, why);
        var net = y.TotalDebt!.Value - (y.Cash ?? 0);
        if (net <= 0) return new(title, "té més caixa que deute", CheckResult.Good, why);
        if (y.Ebitda <= 0) return new(title, "deute i EBITDA negatiu", CheckResult.Bad, why);
        var ratio = net / y.Ebitda!.Value;
        return new(title, $"{Format.Number(ratio)} anys", ratio <= 2 ? CheckResult.Good : ratio <= 4 ? CheckResult.Doubtful : CheckResult.Bad, why);
    }

    private static Check ReturnOnEquity(List<YearFigures> years)
    {
        const string title = "Rendibilitat (ROE)", why = "Benefici que treu dels diners dels accionistes. Més del 15 % sostingut sol indicar un bon negoci, però molt deute l'infla.";
        var y = years.LastOrDefault(y => y.NetIncome is not null && y.Equity is not null);
        if (y is null) return Missing(title, why);
        if (y.Equity <= 0) return new(title, "patrimoni negatiu", CheckResult.Doubtful, why);
        var roe = y.NetIncome!.Value / y.Equity!.Value;
        return new(title, Format.Percent(roe), Grade(roe, 0.15, 0.05), why);
    }

    private static Check Dilution(List<YearFigures> years)
    {
        const string title = "Nombre d'accions", why = "Si l'empresa emet accions noves, la teva part es fa més petita. Si en recompra, es fa més gran.";
        var known = years.Where(y => y.DilutedShares > 0).ToList();
        if (known.Count < 2) return Missing(title, why);
        var g = Indicators.Annualized(known[^1].DilutedShares!.Value / known[0].DilutedShares!.Value - 1, known[0].PeriodEnd, known[^1].PeriodEnd);
        return new(title, $"{Format.Percent(g)} l'any", g <= 0.01 ? CheckResult.Good : g <= 0.04 ? CheckResult.Doubtful : CheckResult.Bad, why);
    }

    private static Check Valuation(PriceHistory prices, Fundamentals? f, List<YearFigures> years)
    {
        const string title = "Preu / benefici (PER)", why = "Quants anys de benefici pagues en comprar l'acció. Alt vol dir que el mercat ja espera molt creixement; compara'l amb empreses del mateix sector.";
        if (f?.PriceToEarnings(prices) is { } pe)
            return new(title, Format.Number(pe), pe <= 20 ? CheckResult.Good : pe <= 35 ? CheckResult.Doubtful : CheckResult.Bad, why);
        return f?.EarningsPerShare <= 0 || (f?.EarningsPerShare is null && years.LastOrDefault(y => y.NetIncome is not null)?.NetIncome < 0)
            ? new(title, "sense beneficis", CheckResult.Bad, why) : Missing(title, why);
    }

    private static Check Trend(IReadOnlyList<Bar> bars)
    {
        const string title = "Tendència", why = "Compara el preu amb la mitjana simple de les últimes 200 sessions (SMA 200). Per sobre, la tendència de fons és alcista; no garanteix que continuï.";
        if (Indicators.Sma(bars.Select(b => b.Close).ToList(), 200)[^1] is not { } avg) return Missing(title, why);
        var d = bars[^1].Close / avg - 1;
        return new(title, $"{Format.Percent(d)} vs. SMA 200", Grade(d, 0, -0.05), why);
    }

    private static Check Risk(IReadOnlyList<Bar> bars)
    {
        const string title = "Pitjor caiguda (5 anys)", why = "El que hauries perdut comprant en el pitjor moment. Pregunta't si ho hauries aguantat sense vendre.";
        var from = bars[^1].Date.AddYears(-5);
        var recent = bars.Where(b => b.Date >= from).Select(b => b.Adjusted).ToList();
        if (recent.Count < 250) return Missing(title, why);
        var dd = Indicators.MaxDrawdown(recent);
        return new(title, Format.Percent(dd), Grade(dd, -0.35, -0.55), why);
    }

    private static CheckResult Grade(double value, double good, double doubtful) =>
        value >= good ? CheckResult.Good : value >= doubtful ? CheckResult.Doubtful : CheckResult.Bad;

    private static Check Missing(string title, string why) => new(title, "sense dades", CheckResult.Unknown, why);
    private static Check NotForBanks(string title, string why) => new(title, "no aplicable a bancs", CheckResult.Unknown, why);
}
