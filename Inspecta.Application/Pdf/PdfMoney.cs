using System.Globalization;

namespace Inspecta.Application.Pdf;

/// <summary>How an amount of money is printed. Prices are stored in piastres; whole amounts print without decimals.</summary>
public static class PdfMoney
{
    /// <summary>Printed where there is no amount.</summary>
    public const string None = "—";

    /// <summary><c>12,000</c>, or <c>12,000.50</c> when the amount is not whole.</summary>
    public static string Number(long piastres) => (piastres / 100m).ToString(piastres % 100 == 0 ? "N0" : "N2", CultureInfo.InvariantCulture);

    /// <summary><c>12,000 EGP</c>, or a dash when there is no amount.</summary>
    public static string Format(long? piastres, string currency = "EGP") => piastres is long value ? $"{Number(value)} {currency}" : None;
}
