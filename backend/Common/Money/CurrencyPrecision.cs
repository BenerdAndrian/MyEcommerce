// Số chữ số thập phân (minor unit) theo ISO 4217, dùng để làm tròn tiền theo đúng tiền tệ.
public static class CurrencyPrecision
{
    private static readonly HashSet<string> ZeroDecimalCurrencies =
    [
        "BIF", "CLP", "DJF", "GNF", "ISK", "JPY", "KMF", "KRW", "PYG",
        "RWF", "UGX", "UYI", "VND", "VUV", "XAF", "XOF", "XPF"
    ];

    private static readonly HashSet<string> ThreeDecimalCurrencies =
    [
        "BHD", "IQD", "JOD", "KWD", "LYD", "OMR", "TND"
    ];

    public static string Normalize(string? currency)
    {
        return (currency ?? string.Empty).Trim().ToUpperInvariant();
    }

    public static int GetDecimals(string? currency)
    {
        var code = Normalize(currency);

        if (ZeroDecimalCurrencies.Contains(code))
            return 0;

        if (ThreeDecimalCurrencies.Contains(code))
            return 3;

        return 2;
    }

    public static decimal Round(decimal amount, string? currency)
    {
        return Math.Round(amount, GetDecimals(currency), MidpointRounding.AwayFromZero);
    }
}
