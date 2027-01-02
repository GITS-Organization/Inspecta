using Inspecta.Application.Interfaces;
using Inspecta.Application.Pdf;
using Inspecta.Domain.Entities;

namespace Inspecta.Application.Services;

/// <summary>Builds a new draft quotation of a request: a first one from what the request asks for, or a revision that starts with the one before.</summary>
internal sealed class QuoteDraftBuilder(IRequestRepository requests, ICompanyBrandingProvider? branding)
{
    public async Task<Quote> BuildAsync(
        InspectionRequest request,
        IReadOnlyList<Quote> existingQuotes,
        Quote? previous,
        int? requestedValidForDays,
        Guid actorId,
        CancellationToken cancellationToken)
    {
        // The placeholder of a man day is not a quotation: its real ones count from 1.
        var version = existingQuotes.Where(quote => !quote.IsPlaceholder).Select(quote => quote.Version).DefaultIfEmpty(0).Max() + 1;
        var validForDays = requestedValidForDays ?? previous?.ValidForDays ?? Quote.DefaultValidForDays;
        var clientName = string.IsNullOrWhiteSpace(request.ClientName) ? null : request.ClientName;
        var items = FirstLines(request, previous);
        var sourceEmail = previous is null ? await requests.GetEmailAsync(request.Id, cancellationToken) : null;
        var contactName = previous?.ContactName ?? sourceEmail?.FromName;
        var quote = Quote.Create(
            request.Id,
            version,
            0,
            DateTimeOffset.UtcNow.AddDays(validForDays),
            actorId,
            requestNumber: previous is null ? null : Quote.NextRevisionNumber(previous.ProposalNumber, version),
            clientName: clientName,
            quotationNumber: previous?.QuotationNumber,
            contactName: contactName);
        quote.SetDraftDetails(
            items,
            previous?.Message,
            Summarize(request),
            clientName,
            previous?.GetNotes() ?? QuotationDefaults.NotesFor(branding is null ? null : await branding.GetAsync(request.ManagerId, cancellationToken)),
            previous?.GetScopeOfWork(),
            validForDays);
        // A revision starts from the previous discount, like prices and notes; the coordinator can change it.
        if (previous is { DiscountPercent: > 0m })
            quote.SetDiscount(previous.DiscountPercent);
        if (previous is not null)
        {
            quote.SetVat(previous.VatPercent);
            quote.CopyCoverFrom(previous);
            quote.SetCurrency(previous.Currency);
            if (previous.GetPricingHeadings() is { } headings) quote.SetPricingHeadings(headings);
        }

        return quote;
    }

    private static IReadOnlyList<QuoteItem> FirstLines(InspectionRequest request, Quote? previous)
    {
        if (!request.QuotationIsSeparate) return previous is null ? QuoteLines(request, _ => null, null) : LinesOf(previous, request);
        // A man day: the machines found on site are not sold by themselves; the coordinator adds the ones to print. A later quotation goes on with
        // the rows of the one before as they are.
        return previous?.GetItems() ?? [QuoteItem.ManDay(DaysOf(request), null)];
    }

    // The lines a quotation goes on with: a written table is taken as it is; otherwise they follow the request's items, and the ones already priced
    // keep their price.
    public static IReadOnlyList<QuoteItem> LinesOf(Quote quote, InspectionRequest request)
    {
        var lines = quote.GetItems();
        if (quote.HasPricingTable) return lines;
        var prices = lines
            .Where(item => item.RequestItemId is not null)
            .ToDictionary(item => item.RequestItemId!.Value, item => item.UnitPricePiastres);
        return QuoteLines(
            request, item => prices.TryGetValue(item.Id, out var price) ? price : null, lines.FirstOrDefault(line => line.IsManDay)?.UnitPricePiastres);
    }

    // A man day requested by itself is one day unless it says more.
    private static int DaysOf(InspectionRequest request) => request.ManDayDays ?? (request.QuotationIsSeparate ? 1 : 0);

    private static QuoteItem ToQuoteItem(RequestItem item, long? unitPricePiastres) => QuoteItem.Create(
        item.Id,
        item.Type ?? item.Name,
        item.Quantity,
        unitPricePiastres,
        Quote.DefaultPricingUnit,
        item.Name,
        item.PrNumber);

    // The lines of a quotation: one for each machine of the request, then the man day when the request asks for one.
    public static QuoteItem[] QuoteLines(InspectionRequest request, Func<RequestItem, long?> priceOf, long? manDayPricePiastres)
    {
        var lines = request.Items.Select(item => ToQuoteItem(item, priceOf(item))).ToList();
        if (DaysOf(request) is > 0 and var days) lines.Add(QuoteItem.ManDay(days, manDayPricePiastres));
        return lines.ToArray();
    }

    public static string Summarize(InspectionRequest request) =>
        string.Join(", ", request.Items.Select(item => $"{item.Name} x {item.Quantity}")
            .Concat(DaysOf(request) is > 0 and var days ? [$"{QuoteItem.ManDayType} x {days}"] : []));
}
