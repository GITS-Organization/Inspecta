using Inspecta.Application.Pdf;
using Inspecta.Application.Pdf.Models;
using Inspecta.Domain.Entities;

namespace Inspecta.Application.Services;

internal static class QuotationPdfModelFactory
{
    private const int MaxSubjectLength = 80;

    // The subject of a written table with no machine in it, until the coordinator types one.
    private const string ServicesSubject = "Inspection services";

    // A draft previews (and is sent) as if issued now; a quotation that was already sent keeps its dates. print is what the company and the coordinator print
    // (the saved content and the signature lines), the snapshot of a sent quotation or the live values of a draft; without it the quotation prints as it did before it existed.
    public static QuotationPdfModel Create(
        Quote quote, InspectionRequest request, string preparedBy, DateTimeOffset now, CompanyBranding? branding = null, QuotationContentSnapshot? print = null)
    {
        var issuedAt = quote.SentAt ?? now;
        var validUntil = quote.IsSent ? quote.ValidUntil : issuedAt.AddDays(quote.ValidForDays);
        var items = quote.GetItems();
        return new QuotationPdfModel(
            quote.ProposalNumber,
            quote.QuotationNumber ?? $"QT-{quote.CreatedAt.Year}-{quote.Id.ToString("N")[..6].ToUpperInvariant()}",
            quote.ClientName ?? request.ClientName,
            quote.ContactName,
            quote.Subject ?? SuggestedSubject(quote),
            issuedAt,
            validUntil,
            quote.ValidForDays,
            print?.PreparedBy ?? preparedBy,
            print?.PreparedByTitle ?? QuotationDefaults.PreparedByTitle,
            quote.Message,
            items
                .Select(item => new QuotationPdfItem(
                    item.Type, item.Description ?? item.Type, item.PrNumber, item.Quantity, item.UnitPricePiastres, item.PricingUnit))
                .ToArray(),
            quote.GetScopeOfWork(),
            quote.GetNotes(),
            branding?.ToQuotationProfile(),
            branding,
            quote.DiscountPercent,
            quote.VatPercent,
            print?.Content,
            print?.PreparedByPhone,
            print?.PreparedByEmail,
            quote.HeaderTitle,
            print?.Client);
    }

    // "Mobile crane, Air receiver": the distinct item types in order. What the document prints as its subject until the coordinator types one.
    public static string SuggestedSubject(Quote quote)
    {
        var subject = string.Join(", ", quote.GetItems().Where(item => item.IsMachine).Select(item => item.Type).Distinct(StringComparer.OrdinalIgnoreCase));
        if (subject.Length == 0 && quote.HasPricingTable) return ServicesSubject;
        return subject.Length <= MaxSubjectLength ? subject : subject[..(MaxSubjectLength - 1)].TrimEnd() + "…";
    }
}
