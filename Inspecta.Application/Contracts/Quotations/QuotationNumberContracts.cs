using System.ComponentModel.DataAnnotations;

namespace Inspecta.Application.Contracts.Quotations;

/// <summary>A quotation number used in the company: the number without its revision, who used it and when. Never the client or a price.</summary>
public sealed record TakenNumberResponse(string Number, string? TakenBy, DateTimeOffset TakenAt);

/// <summary>What the quotation number box shows when it opens.</summary>
/// <param name="Suggested">The next free number, written in the company's format; <c>null</c> while the company has no format. Nothing is reserved by reading it.</param>
/// <param name="Last">The last number of the company's sequence that was used (the last one of any shape while there is no format).</param>
/// <param name="Recent">The last ten numbers used in the company, newest first.</param>
public sealed record QuotationNumbersResponse(string? Suggested, TakenNumberResponse? Last, IReadOnlyList<TakenNumberResponse> Recent);

/// <summary>Whether a typed number can be used for this request.</summary>
/// <param name="TakenBy">Who used it, when it is taken.</param>
/// <param name="Suggested">A free number to offer instead, when it is taken and the company has a format.</param>
public sealed record QuotationNumberCheckResponse(bool Available, string? TakenBy, DateTimeOffset? TakenAt, string? Suggested);

/// <summary>How the company writes its quotation numbers. All empty while it was never set: nothing is suggested then.</summary>
/// <param name="Next">The number that would be suggested now.</param>
public sealed record QuotationNumberFormatResponse(
    string? Pattern, int? StartAt, bool RestartsEachYear, int MinDigits, string? Next, DateTimeOffset? UpdatedAt);

public sealed record SaveQuotationNumberFormatRequest
{
    /// <summary>The text of a number with <c>{number}</c> once, and optionally <c>{year}</c>, <c>{yy}</c> or <c>{month}</c>, for example <c>INT/{number}/{year} rev01</c>.</summary>
    [Required, MaxLength(64)]
    public required string Pattern { get; init; }

    /// <summary>The first number to suggest: one more than the last number the company used. Numbers already used are skipped.</summary>
    public required int StartAt { get; init; }

    /// <summary>Start again from 1 every year (the format must have the year).</summary>
    public bool RestartsEachYear { get; init; }

    /// <summary>Fill the number with zeros up to this many digits, 1 to 8 (3 writes 7 as 007).</summary>
    public int MinDigits { get; init; } = 1;
}
