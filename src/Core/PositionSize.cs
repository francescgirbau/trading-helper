namespace TradingHelper.Core;

/// <summary>Quantes accions es poden comprar sense passar de la pèrdua màxima, si es ven al preu de sortida.</summary>
/// <param name="Cost">Diners que cal posar-hi, en la divisa de l'acció.</param>
/// <param name="Loss">El que es perd venent al preu de sortida, en la divisa de l'acció.</param>
public sealed record PositionSize(double Shares, double Cost, double Loss)
{
    /// <summary>Exemple d'un preu que cau de cop: es ven un 10 % per sota de la sortida.</summary>
    public const double Gap = 0.10;

    /// <param name="maxLoss">En la mateixa divisa que els preus.</param>
    public static PositionSize Calculate(double entry, double exit, double maxLoss)
    {
        if (!(exit > 0 && entry > exit && maxLoss > 0)) throw new ArgumentException("La sortida ha de ser per sota de l'entrada i la pèrdua, positiva.");
        // El marge evita que 0,30 / 0,10 doni 2 accions per culpa dels decimals binaris.
        var shares = Math.Floor(maxLoss / (entry - exit) + 1e-6);
        return new(shares, shares * entry, shares * (entry - exit));
    }

    /// <summary>La pèrdua si el preu salta per sota de la sortida i es ven a <paramref name="price"/>.</summary>
    public double LossAt(double price) => Cost - Shares * price;
}

/// <summary>La divisa en què es paguen les accions. Algunes borses donen els preus en cèntims: Londres, en penics (GBp).</summary>
/// <param name="PerUnit">Quantes unitats del preu fan una unitat de la divisa.</param>
public sealed record Money(string Currency, double PerUnit)
{
    public static Money Of(string priceCurrency) => priceCurrency switch
    {
        "GBp" or "GBX" => new("GBP", 100),
        "ZAc" => new("ZAR", 100),
        "ILA" => new("ILS", 100),
        _ => new(priceCurrency, 1),
    };

    /// <summary>Símbol de Yahoo amb els euros que val una unitat de la divisa. Null si ja són euros o no se sap quina és.</summary>
    public string? EuroRateSymbol => Currency is "EUR" or "" ? null : $"{Currency}EUR=X";
}
