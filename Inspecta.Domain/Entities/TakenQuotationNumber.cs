using System.Text.RegularExpressions;

namespace Inspecta.Domain.Entities;

/// <summary>
/// A quotation number a request of the company uses. The company and the <see cref="Key"/> are the primary key, so the database itself refuses
/// the same number for a second request, also when two people save at the same moment. The revisions of one request share one row.
/// </summary>
public sealed partial class TakenQuotationNumber
{
    private TakenQuotationNumber() { }

    /// <summary>The company, the same id as the tenant everywhere else.</summary>
    public Guid ManagerId { get; private set; }

    /// <summary>What two numbers are compared by: see <see cref="KeyOf"/>.</summary>
    public string Key { get; private set; } = string.Empty;

    /// <summary>The number as it was typed, without its revision, to be shown to colleagues.</summary>
    public string Number { get; private set; } = string.Empty;

    public Guid RequestId { get; private set; }
    public Guid? TakenById { get; private set; }
    public DateTimeOffset TakenAt { get; private set; }

    /// <summary>Its place in the company's sequence; empty when the number is not written in the company's format.</summary>
    public int? Sequence { get; private set; }

    /// <summary>The year written in the number, when the format has one.</summary>
    public int? SequenceYear { get; private set; }

    public static TakenQuotationNumber Create(
        Guid companyId, string number, Guid requestId, Guid takenById, QuotationNumberFormat? format, DateTimeOffset? now = null)
    {
        if (companyId == Guid.Empty || requestId == Guid.Empty) throw new ArgumentException("Company and request are required.");
        var taken = new TakenQuotationNumber
        {
            ManagerId = companyId,
            Key = KeyOf(number),
            Number = WithoutRevision(number),
            RequestId = requestId,
            TakenById = takenById,
            TakenAt = now ?? DateTimeOffset.UtcNow
        };
        taken.PlaceIn(format);
        return taken;
    }

    /// <summary>Finds the place of the number in the company's sequence again, after the format changed.</summary>
    public void PlaceIn(QuotationNumberFormat? format)
    {
        var place = format?.Read(Key);
        Sequence = place?.Number;
        SequenceYear = place?.Year;
    }

    /// <summary>The same for every way of writing one number: capitals, spaces and the revision do not count.</summary>
    public static string KeyOf(string number) => Compact(WithoutRevision(number));

    /// <summary>The number without a trailing <c>rev01</c> and what separates the two. A number that is only a revision stays as it is.</summary>
    public static string WithoutRevision(string number)
    {
        var typed = number.Trim();
        var reference = Revision().Replace(typed, string.Empty).Trim();
        return reference.Length == 0 ? typed : reference;
    }

    internal static string Compact(string text) => string.Concat(text.Where(letter => !char.IsWhiteSpace(letter))).ToUpperInvariant();

    // "rev" at the end of a word (PREV12) is not a revision.
    [GeneratedRegex(@"(?:[\s\-/_.,]+|(?<![A-Za-z]))rev[\s.\-]*\d{1,6}\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex Revision();
}
