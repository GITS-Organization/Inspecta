using Inspecta.Application.Pdf.Models;
using Inspecta.Domain.Entities;

namespace Inspecta.Application.Services;

public static class InvoicePdfModelFactory
{
    public static InvoicePdfModel Create(Invoice invoice, Client? client, CompanyBranding? company)
    {
        // A profile that keeps the built-in details prints the built-in company; its tax details are still its own.
        var own = company is { UsesBuiltInDetails: false };
        var lines = invoice.GetItems().Select(item => new InvoicePdfLine(
            item.Type,
            string.Join(" - ", new[] { item.Description, item.PrNumber is null ? null : $"PR {item.PrNumber}" }.Where(value => !string.IsNullOrWhiteSpace(value))),
            item.Quantity,
            item.PricingUnit,
            item.UnitPricePiastres,
            item.TotalPiastres,
            WrittenQuantity(item),
            item.Cells?.UnitPriceText,
            item.AmountWord)).ToList();
        return new InvoicePdfModel(
            invoice.Number,
            InvoiceCalendar.Of(invoice.CreatedAt),
            own ? company!.Name : null,
            Clean(company?.TaxRegistrationNumber),
            Clean(company?.ActivityCode),
            own ? Clean(company!.Address) : null,
            Clean(invoice.QuotationReference),
            invoice.ClientName,
            Clean(client?.TaxNumber),
            Clean(client?.Address),
            lines,
            invoice.SubtotalPiastres,
            invoice.DiscountPercent,
            invoice.DiscountPiastres,
            invoice.VatPercent,
            invoice.VatPiastres,
            invoice.TotalPiastres,
            invoice.PaidPiastres,
            invoice.BalancePiastres,
            company,
            invoice.Currency);
    }

    /// <summary>The quantity and unit of a row the coordinator wrote, as <c>3 / Day</c> or only the part there is; null for an earlier line.</summary>
    public static string? WrittenQuantity(QuoteItem item) => item.Cells is { } cells
        ? string.Join(" / ", new[] { cells.Quantity, cells.Unit }.Where(part => part is not null))
        : null;

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
