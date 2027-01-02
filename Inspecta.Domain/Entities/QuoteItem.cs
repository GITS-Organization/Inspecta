using System.Globalization;
using System.Text.RegularExpressions;

namespace Inspecta.Domain.Entities;

/// <summary>
/// One priced line of a quotation: copied from a request item, or a row the coordinator wrote (<see cref="Row"/>, which fills <paramref name="Cells"/>).
/// </summary>
public sealed partial record QuoteItem(
    Guid? RequestItemId,
    string Type,
    int Quantity,
    long? UnitPricePiastres,
    string PricingUnit,
    string? Description = null,
    string? PrNumber = null,
    QuoteItemCells? Cells = null)
{
    /// <summary>The type of the line that sells an inspector's day: it is not a machine, so it has no request item.</summary>
    public const string ManDayType = "Man day";

    public const string ManDayPricingUnit = "Per Day";

    /// <summary>The type of a written row that is not one of the request's machines.</summary>
    public const string ServiceType = "Service";

    public const int MaxDescriptionLength = 500;
    public const int MaxUnitLength = 40;
    public const int MaxQuantityLength = 20;
    public const int MaxPriceTextLength = 40;
    public const int MaxAmountTextLength = 40;

    /// <summary>The highest unit price or amount of a written row: 1,000,000,000 in its currency.</summary>
    public const long MaxRowPiastres = 100_000_000_000;

    /// <summary>True for the man day line of a quotation.</summary>
    public bool IsManDay => RequestItemId is null && Type == ManDayType;

    /// <summary>The man day line: <paramref name="days"/> days of one inspector at a price per day.</summary>
    public static QuoteItem ManDay(int days, long? pricePerDayPiastres) =>
        Create(null, ManDayType, days, pricePerDayPiastres, ManDayPricingUnit, "Man day (inspector)");

    /// <summary>True for a line that stands for equipment: it is counted in the units and named in the subject.</summary>
    public bool IsMachine => Cells is null ? !IsManDay : RequestItemId is not null;

    /// <summary>The word printed in place of the amount; null when the row has a number.</summary>
    public string? AmountWord => Cells?.AmountText;

    /// <summary>A line counts as priced once it has a price above zero; a written row, once it has an amount or a word in its place.</summary>
    public bool IsPriced => Cells is null ? UnitPricePiastres is > 0 : TotalPiastres > 0 || AmountWord is not null;

    public long TotalPiastres => Cells is null
        ? checked(Quantity * (UnitPricePiastres ?? 0))
        : Cells.AmountPiastres ?? (long)(Cells.AmountText is null ? Product(Cells.Quantity, UnitPricePiastres) : 0);

    // Quantity x unit price, to the nearest piastre, a half going up; zero when one of them is not a number.
    private static decimal Product(string? quantity, long? unitPricePiastres)
    {
        if (QuantityOf(quantity) is not { } count || unitPricePiastres is not > 0) return 0m;
        // A count this high is over the limit at any price, and the multiplication itself could overflow.
        return count > MaxRowPiastres ? count : Math.Round(count * unitPricePiastres.Value, 0, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// The number a typed quantity stands for, or null. Arabic digits count as digits and <c>1,500</c> is fifteen hundred; <c>1,5</c> is not a
    /// number, so it can never be read as fifteen.
    /// </summary>
    public static decimal? QuantityOf(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var latin = string.Concat(text.Trim().Select(letter => letter switch
        {
            >= '٠' and <= '٩' => (char)('0' + (letter - '٠')),
            >= '۰' and <= '۹' => (char)('0' + (letter - '۰')),
            '٫' => '.',
            '٬' => ',',
            _ => letter
        }));
        return NumberPattern().IsMatch(latin) && decimal.TryParse(latin, NumberStyles.AllowDecimalPoint | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;
    }

    [GeneratedRegex(@"^([0-9]+|[0-9]{1,3}(,[0-9]{3})+)(\.[0-9]+)?\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex NumberPattern();

    /// <summary>
    /// A row as the coordinator wrote it. The amount is what was typed, else quantity x unit price, else none yet; a word in its place is printed and
    /// not added. A word with a digit in it is refused, so an amount written as text can never be left out of the total.
    /// </summary>
    public static QuoteItem Row(
        Guid? requestItemId,
        string? type,
        string? prNumber,
        string? description,
        string? unit,
        string? quantity,
        long? unitPricePiastres,
        string? unitPriceText,
        long? amountPiastres,
        string? amountText)
    {
        var cells = new QuoteItemCells(
            Clean(unit, "The unit", MaxUnitLength),
            Clean(quantity, "The quantity", MaxQuantityLength),
            Clean(unitPriceText, "The unit price", MaxPriceTextLength),
            amountPiastres,
            Clean(amountText, "The amount", MaxAmountTextLength));
        var cleanDescription = Clean(description, "The description", MaxDescriptionLength, keepLines: true);
        EnsureInRange(unitPricePiastres, "The unit price");
        EnsureInRange(amountPiastres, "The amount");
        if (unitPricePiastres is not null && cells.UnitPriceText is not null)
            throw new ArgumentException("The unit price is a number or a text, not both.");
        if (amountPiastres is not null && cells.AmountText is not null)
            throw new ArgumentException("The amount is a number or a word, not both.");
        if (cells.AmountText is { } word && word.Any(char.IsDigit))
            throw new ArgumentException("Write the amount as a number. Only a word such as Included can take its place.");
        if (amountPiastres is null && Product(cells.Quantity, unitPricePiastres) > MaxRowPiastres)
            throw new ArgumentException("The amount is too high.");

        var count = QuantityOf(cells.Quantity);
        return new QuoteItem(
            requestItemId,
            string.IsNullOrWhiteSpace(type) ? ServiceType : type.Trim(),
            count is >= 1 and <= 1_000_000 && decimal.Truncate(count.Value) == count ? (int)count.Value : 1,
            unitPricePiastres,
            cells.Unit ?? Quote.DefaultPricingUnit,
            cleanDescription,
            string.IsNullOrWhiteSpace(prNumber) ? null : prNumber.Trim(),
            cells);
    }

    private static void EnsureInRange(long? piastres, string field)
    {
        if (piastres is < 0) throw new ArgumentException($"{field} cannot be negative.");
        if (piastres is > MaxRowPiastres) throw new ArgumentException($"{field} is too high.");
    }

    private static string? Clean(string? value, string field, int maxLength, bool keepLines = false)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var text = string.Concat(value.ReplaceLineEndings("\n").Select(letter => char.IsControl(letter) && !(keepLines && letter == '\n') ? ' ' : letter)).Trim();
        return text.Length > maxLength ? throw new ArgumentException($"{field} cannot be longer than {maxLength} characters.") : text;
    }

    public static QuoteItem Create(
        Guid? requestItemId,
        string type,
        int quantity,
        long? unitPricePiastres,
        string pricingUnit,
        string? description = null,
        string? prNumber = null)
    {
        if (string.IsNullOrWhiteSpace(type))
            throw new ArgumentException("Quote item type is required.", nameof(type));
        if (quantity < 1)
            throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be at least one.");
        if (unitPricePiastres is < 0)
            throw new ArgumentOutOfRangeException(nameof(unitPricePiastres));
        if (string.IsNullOrWhiteSpace(pricingUnit))
            throw new ArgumentException("Pricing unit is required.", nameof(pricingUnit));

        return new QuoteItem(
            requestItemId,
            type.Trim(),
            quantity,
            unitPricePiastres,
            pricingUnit.Trim(),
            string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
            string.IsNullOrWhiteSpace(prNumber) ? null : prNumber.Trim());
    }
}
