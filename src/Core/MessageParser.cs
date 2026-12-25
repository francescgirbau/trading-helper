using System.Globalization;
using System.Text.RegularExpressions;

namespace TradingHelper.Core;

public sealed record FoundIdea(string Symbol, string Author, DateOnly Date, Direction Direction, string Text, bool Certain);

/// <summary>Troba idees d'accions en text copiat de Discord (o de qualsevol altre lloc).</summary>
public static partial class MessageParser
{
    // «Marc — 20/12/2026 15:41», «Marc — Ayer a las 15:41», «Marc — 15:41»
    [GeneratedRegex(@"^\s*(?<author>\S.{0,60}?)\s*[—–]\s*(?<when>.*\d{1,2}:\d{2}.*)$")]
    private static partial Regex Header();

    [GeneratedRegex(@"\b(\d{1,2})/(\d{1,2})/(\d{4}|\d{2})\b")]
    private static partial Regex DatePattern();

    [GeneratedRegex(@"\b(\d{4})-(\d{1,2})-(\d{1,2})\b")]
    private static partial Regex IsoDate();

    // El mes en lletres, en català, castellà o anglès: «20 de diciembre de 2026», «20 des. 2026», «December 20, 2026».
    private static readonly string[][] MonthStarts =
        [["gen", "ene", "jan"], ["feb"], ["mar"], ["abr", "apr"], ["mai", "may"], ["jun"], ["jul"], ["ag", "aug"], ["set", "sep"], ["oct"], ["nov"], ["des", "dic", "dec"]];
    private const string MonthName = @"(?<m>(?:gen|ene|jan|feb|mar|abr|apr|mai|may|jun|jul|ag|aug|set|sep|oct|nov|des|dic|dec)\p{L}*)\.?";

    [GeneratedRegex(@"\b(?<d>\d{1,2})\s+(?:de\s+|d['’])?" + MonthName + @",?\s+(?:de\s+|del\s+)?(?<y>\d{4})\b", RegexOptions.IgnoreCase)]
    private static partial Regex DayAndMonth();

    [GeneratedRegex(@"\b" + MonthName + @"\s+(?<d>\d{1,2}),?\s+(?<y>\d{4})\b", RegexOptions.IgnoreCase)]
    private static partial Regex MonthAndDay();

    [GeneratedRegex(@"(?<![\w$])\$(?<s>[A-Za-z]{1,5}(?:[.-][A-Za-z]{1,2})?)(?!\w)")]
    private static partial Regex CashTag();

    // Símbol amb borsa europea: SAN.MC, ASML.AS, SAP.DE
    [GeneratedRegex(@"(?<![\w$.])(?<s>[A-Z0-9]{1,6}\.(?:MC|AS|DE|PA|MI|L|SW|LS|BR|ST|CO|HE|OL|VI|IR))(?!\w)")]
    private static partial Regex Suffixed();

    [GeneratedRegex(@"(?<![\w$./])(?<s>[A-Z]{2,5})(?![\w/])")]
    private static partial Regex Bare();

    [GeneratedRegex(@"\b(short|shorts|bearish|puts?|sell|selling|vendre|venc|ven|vender|vendo|curts?|cortos?|baixista|bajista|overvalued|sobrevalorada)\b", RegexOptions.IgnoreCase)]
    private static partial Regex BearishWords();

    [GeneratedRegex(@"\b(long|buy|buying|bullish|calls?|comprar|compro|compra|llargs?|largos?|alcista|undervalued|infravalorada)\b", RegexOptions.IgnoreCase)]
    private static partial Regex BullishWords();

    // «Punto a vigilar», «falta ruptura»: encara no és una idea de compra ni de venda.
    [GeneratedRegex(@"\b(vigil\w+|watch|watching|watchlist|falta (la )?(ruptura|confirmaci\w+))\b", RegexOptions.IgnoreCase)]
    private static partial Regex WatchWords();

    public static IReadOnlyList<FoundIdea> Parse(string text, DateOnly defaultDate, DateOnly today, IReadOnlySet<string> knownSymbols, string defaultAuthor = "")
    {
        var found = new List<FoundIdea>();
        var author = defaultAuthor;
        var date = defaultDate;
        var body = new List<string>();
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        var monthFirst = MonthFirst(lines, today);

        foreach (var line in lines)
        {
            if (Header().Match(line) is { Success: true } h && ReadDate(h.Groups["when"].Value, today, monthFirst) is { } d)
            {
                Flush();
                author = h.Groups["author"].Value.Trim();
                date = d;
            }
            else body.Add(line);
        }
        Flush();
        return found;

        void Flush()
        {
            var message = string.Join(' ', body.Select(l => l.Trim()).Where(l => l.Length > 0));
            body.Clear();
            if (message.Length == 0) return;
            // Només és baixista si ho diu clarament i no hi ha també paraules alcistes; l'usuari ho pot canviar.
            var (up, down) = (BullishWords().IsMatch(message), BearishWords().IsMatch(message));
            var direction = !up && !down && WatchWords().IsMatch(message) ? Direction.Watch : down && !up ? Direction.Bearish : Direction.Bullish;
            foreach (var (symbol, certain) in Symbols(message, knownSymbols))
                if (!found.Any(f => f.Symbol == symbol && f.Author == author && f.Date == date))
                    found.Add(new FoundIdea(symbol, author, date, direction, message, certain));
        }
    }

    private static IEnumerable<(string Symbol, bool Certain)> Symbols(string message, IReadOnlySet<string> known)
    {
        var seen = new HashSet<string>();
        foreach (Match m in CashTag().Matches(message))
        {
            var s = m.Groups["s"].Value.ToUpperInvariant();
            // A Yahoo les classes d'accions porten guió: BRK.B és BRK-B.
            if (s.Length > 2 && s[^2] == '.' && s[^1] is 'A' or 'B') s = s.Replace('.', '-');
            if (seen.Add(s)) yield return (s, true);
        }
        foreach (Match m in Suffixed().Matches(message))
            if (seen.Add(m.Groups["s"].Value)) yield return (m.Groups["s"].Value, true);
        // Una paraula en majúscules només compta si és un símbol conegut, i es marca com a dubtosa (ARE, IT, ALL…).
        foreach (Match m in Bare().Matches(message))
        {
            var s = m.Groups["s"].Value;
            if (known.Contains(s) && !seen.Any(x => x == s || x.StartsWith(s + ".")) && seen.Add(s)) yield return (s, false);
        }
    }

    /// <summary>
    /// Discord escriu les dates segons el seu propi idioma, no el del dispositiu. Es dedueix de tot el text enganxat:
    /// un 20/12 o un 12/20 ho aclareixen, un missatge no pot ser del futur i només l'anglès americà fa servir AM i PM.
    /// </summary>
    private static bool MonthFirst(IEnumerable<string> lines, DateOnly today)
    {
        var headers = lines.Select(l => Header().Match(l)).Where(m => m.Success).Select(m => m.Groups["when"].Value).ToList();
        foreach (var when in headers)
        {
            if (DatePattern().Match(when) is not { Success: true } m) continue;
            int a = Number(m.Groups[1]), b = Number(m.Groups[2]);
            if (a > 12) return false;
            if (b > 12) return true;
            if (a == b) continue;
            if (ReadDate(when, today, false) > today) return true;
            if (ReadDate(when, today, true) > today) return false;
        }
        return headers.Any(w => Regex.IsMatch(w, @"\d\s?[AP]M\b"));
    }

    private static DateOnly? ReadDate(string when, DateOnly today, bool monthFirst)
    {
        if (DatePattern().Match(when) is { Success: true } m)
        {
            var (day, month) = monthFirst ? (Number(m.Groups[2]), Number(m.Groups[1])) : (Number(m.Groups[1]), Number(m.Groups[2]));
            if (month > 12) (day, month) = (month, day);
            var year = Number(m.Groups[3]);
            return Valid(year < 100 ? year + 2000 : year, month, day);
        }
        if (IsoDate().Match(when) is { Success: true } iso) return Valid(Number(iso.Groups[1]), Number(iso.Groups[2]), Number(iso.Groups[3]));
        if ((DayAndMonth().Match(when) is { Success: true } d ? d : MonthAndDay().Match(when)) is { Success: true } w)
        {
            var name = w.Groups["m"].Value.ToLowerInvariant();
            return Valid(Number(w.Groups["y"]), Array.FindIndex(MonthStarts, s => s.Any(name.StartsWith)) + 1, Number(w.Groups["d"]));
        }
        return Regex.IsMatch(when, @"\b(yesterday|ayer|ahir)\b", RegexOptions.IgnoreCase) ? today.AddDays(-1) : today;
    }

    private static int Number(Group g) => int.Parse(g.Value, CultureInfo.InvariantCulture);

    private static DateOnly? Valid(int year, int month, int day) =>
        year is >= 1 and <= 9999 && month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, month) ? new(year, month, day) : null;
}
