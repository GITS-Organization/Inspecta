using System.ComponentModel.DataAnnotations;

namespace Inspecta.Application.Contracts.Quotations;

/// <summary>The pricing table as the coordinator wrote it. It replaces every line of the quotation; the request and its machines do not change.</summary>
public sealed record PricingTableRequest
{
    /// <summary>
    /// The five headings that can be changed, in order; a blank one is the usual heading. Left out: the current ones stay. The last two columns are
    /// always <c>Currency</c> and <c>Amount</c>.
    /// </summary>
    public IReadOnlyList<string?>? Headings { get; init; }

    /// <summary>The one currency of the whole quotation, from <c>currencies</c> of the response. Left out: the current one stays. Empty: <c>EGP</c>.</summary>
    [MaxLength(10)]
    public string? Currency { get; init; }

    /// <summary>1 to 100 rows, in order. A row with nothing in it is dropped.</summary>
    [Required]
    public required IReadOnlyList<PricingRowRequest> Rows { get; init; }
}

/// <summary>
/// One row. The amount printed is <c>amountPiastres</c> when given, else quantity x unit price when both are numbers; <c>amountText</c> is a word
/// printed in its place and not added, such as <c>Included</c>. Every amount is in hundredths of the quotation's currency.
/// </summary>
public sealed record PricingRowRequest
{
    /// <summary>The machine of the request this row stands for, as the response gave it; empty for any other row.</summary>
    public Guid? RequestItemId { get; init; }

    public string? Description { get; init; }
    public string? Unit { get; init; }

    /// <summary>Free text. It counts as a number when it is one: <c>3</c>, <c>1.5</c>, <c>1,500</c>, in Latin or Arabic digits.</summary>
    public string? Quantity { get; init; }

    public long? UnitPricePiastres { get; init; }

    /// <summary>A text in place of the unit price, such as <c>As agreed</c>.</summary>
    public string? UnitPriceText { get; init; }

    public long? AmountPiastres { get; init; }
    public string? AmountText { get; init; }
}

/// <summary>The pricing table to show and edit.</summary>
/// <param name="IsSaved">False while the quotation still has the lines made from the request: the table is then a starting point and nothing of it is stored.</param>
/// <param name="Headings">The five headings that can be changed; the currency and the amount always follow.</param>
/// <param name="RowsWithoutAmount">The numbers (from 1) of the rows that stop the quotation from being sent.</param>
/// <param name="Currencies">The currencies to choose from, in order.</param>
public sealed record PricingTableResponse(
    bool IsSaved,
    IReadOnlyList<string> Headings,
    IReadOnlyList<PricingRowResponse> Rows,
    IReadOnlyList<int> RowsWithoutAmount,
    string Currency,
    IReadOnlyList<string> Currencies);

/// <param name="AmountPiastres">What was typed; empty when the amount is worked out.</param>
/// <param name="TotalPiastres">The amount of the row as the total counts it; 0 for a word.</param>
public sealed record PricingRowResponse(
    Guid? RequestItemId,
    string Description,
    string Unit,
    string Quantity,
    long? UnitPricePiastres,
    string? UnitPriceText,
    long? AmountPiastres,
    string? AmountText,
    long TotalPiastres);

/// <summary>A machine of the job the table has no row for, ready to be added as a row (without a price).</summary>
public sealed record MachineToAdd(Guid RequestItemId, string Description, string Unit, int Quantity);
