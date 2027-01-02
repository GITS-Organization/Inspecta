using System.ComponentModel.DataAnnotations;

namespace Inspecta.Application.Contracts.Quotations;

/// <summary>Saves the draft of an open, unsent quotation.</summary>
public sealed record UpdateQuoteRequest
{
    /// <summary>
    /// The pricing table as the coordinator wrote it. Once a quotation was saved with it, it is always saved with it. Send this or <c>items</c>.
    /// </summary>
    public PricingTableRequest? Table { get; init; }

    /// <summary>
    /// The earlier way to save the prices, for a quotation without a written table: one entry for every item of the request, each exactly once. A price
    /// may stay empty in a draft. Ignored when <c>table</c> is sent; refused with <c>409 pricing_table_used</c> once the quotation has a table.
    /// </summary>
    public IReadOnlyList<UpdateQuoteItem>? Items { get; init; }

    /// <summary>
    /// Price of one day of the man day line, in piastres. Only used when the request asks for a man day (<c>manDayDays</c>); it may stay
    /// empty in a draft but must be set before the quotation is sent.
    /// </summary>
    [Range(0, long.MaxValue)]
    public long? ManDayPricePiastres { get; init; }

    [Range(1, 365)]
    public int? ValidForDays { get; init; }

    /// <summary>What the visit covers, in order.</summary>
    public IReadOnlyList<string>? ScopeOfWork { get; init; }

    /// <summary>Notes printed on the proposal, in order.</summary>
    public IReadOnlyList<string>? Notes { get; init; }

    [MaxLength(4000)]
    public string? Message { get; init; }

    /// <summary>
    /// Discount in percent of the total of all lines, 0 to 100 with at most two decimals. It is taken off before VAT and printed under the
    /// total of the quotation. Leave it out to keep the current one; send <c>0</c> to remove it.
    /// </summary>
    [Range(typeof(decimal), "0", "100")]
    public decimal? DiscountPercent { get; init; }

    /// <summary>
    /// VAT in percent of the total after the discount, 0 to 100 with at most two decimals. New quotations start with no VAT (0); the usual
    /// rate is 14. Send <c>0</c> to leave the VAT out; leave the field out to keep the current one.
    /// </summary>
    [Range(typeof(decimal), "0", "100")]
    public decimal? VatPercent { get; init; }

    /// <summary>
    /// Reference printed on the document and in the email, for example <c>INT/417/2026 rev01</c>. A new quotation has none (empty
    /// <c>proposalNumber</c>): the coordinator types it, and the quotation cannot be sent or accepted without it. A revision starts with the
    /// number of the one it replaces and the next <c>revNN</c>. Leave empty to keep the current one. A number another request of the company
    /// uses is refused with <c>409 quotation_number_taken</c> and nothing is saved; capitals, spaces and the revision do not make it another number.
    /// </summary>
    [MaxLength(64)]
    public string? ProposalNumber { get; init; }

    /// <summary>
    /// <c>true</c> when <c>proposalNumber</c> is the suggestion of <c>GET quotes/numbers</c> and the coordinator did not touch it: if a colleague took
    /// it meanwhile, the next free number is used instead of refusing, and the answer has the old one in <c>proposalNumberReplaced</c>.
    /// </summary>
    public bool? ProposalNumberIsSuggested { get; init; }

    /// <summary>Person the offer is addressed to (the "Attention" line). Defaults to the sender name of the original email.</summary>
    [MaxLength(200)]
    public string? ContactName { get; init; }

    /// <summary>
    /// What the offer is about, printed as the "Subject" of the cover and of the cover letter. The coordinator types it; the response carries
    /// <c>suggestedSubject</c> (worked out from the equipment types) to start from. Leave it out to keep the current one; send an empty
    /// string to clear it, and the suggested one is printed.
    /// </summary>
    [MaxLength(200)]
    public string? Subject { get; init; }

    /// <summary>
    /// Short title printed in the header of every page of the proposal, typed separately from the subject. Leave it out to keep the current
    /// one; send an empty string to clear it, and the subject is printed there.
    /// </summary>
    [MaxLength(100)]
    public string? HeaderTitle { get; init; }

    /// <summary>
    /// The client's phone printed on the cover of this quotation, one or more lines. The box starts with <c>clientDetails.phone</c> of the
    /// response. Send it only when the coordinator changed the box: left out, or sent back as the server shows it now, it changes nothing and
    /// keeps following the client's record. An empty string prints the client's own again. The client's record never changes.
    /// </summary>
    [MaxLength(500)]
    public string? ClientPhone { get; init; }

    /// <summary>The client's email printed on the cover, like <c>clientPhone</c>.</summary>
    [MaxLength(500)]
    public string? ClientEmail { get; init; }

    /// <summary>The client's address printed on the cover, like <c>clientPhone</c>.</summary>
    [MaxLength(500)]
    public string? ClientAddress { get; init; }
}

/// <summary>The price of one request item.</summary>
public sealed record UpdateQuoteItem
{
    public required Guid RequestItemId { get; init; }

    /// <summary>Fixed price per visit in piastres (1 EGP = 100 piastres).</summary>
    [Range(0, long.MaxValue)]
    public long? UnitPricePiastres { get; init; }
}
