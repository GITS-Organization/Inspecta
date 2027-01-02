namespace Inspecta.Application.Pdf.Models;

/// <summary>Data of the technical and commercial offer PDF.</summary>
/// <param name="ProposalNumber">Reference in the page header and the cover letter, for example <c>INT/417/2026 rev01</c>.</param>
/// <param name="QuotationNumber">Number on the cover, for example <c>QT-2026-0142</c>.</param>
/// <param name="ContactName">Person the offer is addressed to ("Attention").</param>
/// <param name="Subject">What is quoted: typed by the coordinator, or worked out from the equipment types, for example <c>Mobile crane, Air receiver</c>.</param>
/// <param name="HeaderTitle">Short title in the header of every page of the proposal layout; empty means the subject.</param>
/// <param name="Client">The client's phone, email and address, printed on the cover of the proposal layout.</param>
/// <param name="Company">Company details and fixed texts; the built-in company profile is used when empty.</param>
/// <param name="Branding">The identity of the team's company (logo, colours); empty means the built-in one.</param>
/// <param name="DiscountPercent">Percentage taken off the total of the lines; above 0 the budget table shows the discount and a new total under the total.</param>
/// <param name="Content">The company's terms, bank accounts and contacts for this quotation. Left out: the built-in content for the built-in layout, nothing for another company.</param>
/// <param name="PreparedByPhone">Printed under the signature when there is one.</param>
/// <param name="PreparedByEmail">Printed under the signature, after the phone, when there is one.</param>
/// <param name="VatPercent">VAT on the total after the discount; above 0 the budget table shows the VAT and the total including it, 0 prints nothing about VAT.</param>
/// <param name="Headings">The five headings of a pricing table the coordinator wrote; null prints the items the earlier way.</param>
/// <param name="Currency">The currency of every amount.</param>
public sealed record QuotationPdfModel(
    string ProposalNumber,
    string QuotationNumber,
    string ClientName,
    string? ContactName,
    string Subject,
    DateTimeOffset IssuedAt,
    DateTimeOffset ValidUntil,
    int ValidForDays,
    string PreparedBy,
    string PreparedByTitle,
    string? Message,
    IReadOnlyList<QuotationPdfItem> Items,
    IReadOnlyList<string> ScopeOfWork,
    IReadOnlyList<string> Notes,
    QuotationCompanyProfile? Company = null,
    CompanyBranding? Branding = null,
    decimal DiscountPercent = 0,
    decimal VatPercent = 0,
    QuotationCompanyContent? Content = null,
    string? PreparedByPhone = null,
    string? PreparedByEmail = null,
    string? HeaderTitle = null,
    QuotationClientDetails? Client = null,
    IReadOnlyList<string>? Headings = null,
    string Currency = "EGP");

/// <summary>One line of the scope of work and budget tables.</summary>
/// <param name="Type">Short name used in the numbered scope list, for example <c>Mobile crane</c>.</param>
public sealed record QuotationPdfItem(
    string Type,
    string Description,
    string? PrNumber,
    int Quantity,
    long? UnitPricePiastres,
    string PricingUnit,
    QuotationPdfCells? Cells = null)
{
    public long? TotalPiastres => Cells is not null ? Cells.AmountPiastres : UnitPricePiastres is long price ? checked(price * Quantity) : null;
}

/// <summary>One row of a written pricing table: every text as it is printed, and the amount the totals add.</summary>
public sealed record QuotationPdfCells(string Unit, string Quantity, string UnitPrice, string Currency, string Amount, long AmountPiastres);
