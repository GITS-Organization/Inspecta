namespace Inspecta.Domain.Entities;

/// <summary>
/// The currencies a quotation and its invoice can be in. All of them have two decimals: a "piastres" field holds hundredths of its currency.
/// There are no exchange rates, so amounts of two currencies are never added together.
/// </summary>
public static class Currencies
{
    public const string Default = "EGP";

    public static readonly IReadOnlyList<string> All = [Default, "USD", "EUR", "GBP", "SAR", "AED"];

    /// <summary>The code as it is stored; none given means <see cref="Default"/>.</summary>
    public static string Require(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return Default;
        var asked = code.Trim().ToUpperInvariant();
        return All.Contains(asked, StringComparer.Ordinal) ? asked : throw new ArgumentException("Choose a currency from the list.");
    }
}
