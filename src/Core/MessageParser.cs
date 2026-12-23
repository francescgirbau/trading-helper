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

    public static IReadOnlyList<FoundIdea> Parse(string text, DateOnly defaultDate, DateOnly today, IReadOnlySet<string> knownSymbols, bool monthFirst = false, string defaultAuthor = "")
    {
        var found = new List<FoundIdea>();
        var author = defaultAuthor;
        var date = defaultDate;
        var body = new List<string>();
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        monthFirst = GuessMonthFirst(lines, today) ?? monthFirst;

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
    /// Discord escriu les dates segons el seu propi idioma, no el de Windows. Es dedueix de tot el text enganxat:
    /// un 20/12 o un 12/20 ho aclareixen, i un missatge no pot ser del futur.
    /// </summary>
    private static bool? GuessMonthFirst(IEnumerable<string> lines, DateOnly today)
    {
        var headers = lines.Select(l => Header().Match(l)).Where(m => m.Success).Select(m => m.Groups["when"].Value).ToList();
        foreach (var when in headers)
        {
            if (DatePattern().Match(when) is not { Success: true } m) continue;
            int a = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), b = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            if (a > 12) return false;
            if (b > 12) return true;
            if (a == b) continue;
            if (ReadDate(when, today, false) > today) return true;
            if (ReadDate(when, today, true) > today) return false;
        }
        return headers.Any(w => Regex.IsMatch(w, @"\d\s?[AP]M\b")) ? true : null;
    }

    private static DateOnly? ReadDate(string when, DateOnly today, bool monthFirst)
    {
        if (DatePattern().Match(when) is { Success: true } m)
        {
            int a = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), b = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            var year = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
            if (year < 100) year += 2000;
            var (day, month) = monthFirst ? (b, a) : (a, b);
            if (month > 12) (day, month) = (month, day);
            if (month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month)) return null;
            return new DateOnly(year, month, day);
        }
        if (Regex.IsMatch(when, @"\b(yesterday|ayer|ahir)\b", RegexOptions.IgnoreCase)) return today.AddDays(-1);
        return today;
    }
}
