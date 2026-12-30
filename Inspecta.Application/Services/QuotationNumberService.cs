using System.Globalization;
using Inspecta.Application.Contracts.Quotations;
using Inspecta.Application.Exceptions;
using Inspecta.Application.Interfaces;
using Inspecta.Domain.Entities;

namespace Inspecta.Application.Services;

/// <summary>
/// The quotation numbers of a company: which one comes next, which were used last, and that no two requests share one. A number is taken when a
/// quotation is saved with it, not when its screen opens. Who may see or change the request is checked by <see cref="QuoteService"/>.
/// </summary>
public sealed class QuotationNumberService(
    IQuotationNumberRepository repository,
    IQuoteRepository quoteRepository,
    IUserRepository userRepository,
    ICompanyRepository? companies = null)
{
    public const string TakenCode = "quotation_number_taken";
    private const int RecentCount = 10;
    private const int SaveAttempts = 5;

    public async Task<QuotationNumbersResponse> GetAsync(InspectionRequest request, CancellationToken cancellationToken = default)
    {
        if (request.ManagerId is not Guid companyId) return new QuotationNumbersResponse(null, null, []);
        var format = await repository.GetFormatAsync(companyId, cancellationToken);
        var rows = (await repository.ListAsync(companyId, cancellationToken)).OrderByDescending(row => row.TakenAt).ToArray();
        var last = rows.FirstOrDefault(row => format is null || row.Sequence is not null);
        var recent = rows.Take(RecentCount).ToArray();
        var names = await userRepository.GetFullNamesAsync(
            recent.Append(last).Select(row => row?.TakenById).OfType<Guid>().Distinct().ToArray(), cancellationToken);
        return new QuotationNumbersResponse(
            format is null ? null : await NextAsync(format, rows, cancellationToken),
            last is null ? null : Map(last),
            recent.Select(Map).ToArray());

        TakenNumberResponse Map(TakenNumberRow row) =>
            new(row.Number, row.TakenById is Guid id ? names.GetValueOrDefault(id) : null, row.TakenAt);
    }

    public async Task<QuotationNumberCheckResponse> CheckAsync(InspectionRequest request, string number, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(number)) throw new ArgumentException("Enter the quotation number to check.");
        if (request.ManagerId is not Guid companyId
            || await repository.FindAsync(companyId, TakenQuotationNumber.KeyOf(number), cancellationToken) is not { } holder
            || holder.RequestId == request.Id)
            return new QuotationNumberCheckResponse(true, null, null, null);
        return new QuotationNumberCheckResponse(
            false, await NameAsync(holder, cancellationToken), holder.TakenAt, await NextAsync(companyId, cancellationToken));
    }

    /// <summary>Why the quotation cannot go out with this number, or <c>null</c> when it can.</summary>
    public async Task<string?> WhyRefusedAsync(InspectionRequest request, string number, CancellationToken cancellationToken = default) =>
        request.ManagerId is Guid companyId
        && await repository.FindAsync(companyId, TakenQuotationNumber.KeyOf(number), cancellationToken) is { } holder
        && holder.RequestId != request.Id
            ? (await TakenAsync(holder, await NextAsync(companyId, cancellationToken), cancellationToken)).Message
            : null;

    /// <summary>
    /// Takes <paramref name="typed"/> for the request and puts it on the quotation, in the current unit of work; <see cref="TrySaveAsync"/> saves it.
    /// Numbers the request no longer uses become free. A number another request has is refused, unless it was only the suggestion the coordinator
    /// left as it was: then the next free one is used.
    /// </summary>
    public async Task<TakenQuotationNumber?> StageAsync(
        InspectionRequest request, Quote quote, string typed, bool isSuggestion, Guid actorId, CancellationToken cancellationToken = default)
    {
        if (request.ManagerId is not Guid companyId)
        {
            quote.SetProposalNumber(typed);
            return null;
        }

        var number = typed.Trim();
        var format = await repository.GetFormatAsync(companyId, cancellationToken);
        var own = await repository.ListOfRequestAsync(companyId, request.Id, cancellationToken);
        TakenQuotationNumber? added = null;
        if (own.All(item => item.Key != TakenQuotationNumber.KeyOf(number)))
        {
            if (await repository.FindAsync(companyId, TakenQuotationNumber.KeyOf(number), cancellationToken) is { } holder)
            {
                var next = await NextAsync(companyId, cancellationToken);
                if (!isSuggestion || next is null) throw await TakenAsync(holder, next, cancellationToken);
                number = next;
            }

            added = TakenQuotationNumber.Create(companyId, number, request.Id, actorId, format);
        }

        quote.SetProposalNumber(number);
        if (added is not null) repository.Add(added);

        var inUse = (await quoteRepository.ListForRequestAsync(request.Id, cancellationToken))
            .Where(item => item.Id != quote.Id && item.HasProposalNumber)
            .Select(item => TakenQuotationNumber.KeyOf(item.ProposalNumber))
            .Append(TakenQuotationNumber.KeyOf(number))
            .ToHashSet();
        foreach (var left in own.Where(item => !inUse.Contains(item.Key))) repository.Remove(left);
        return added;
    }

    /// <summary>Saves the quotation with the number <see cref="StageAsync"/> took; when a colleague saved the same number a moment before, it is staged again.</summary>
    public async Task SaveAsync(
        InspectionRequest request, Quote quote, string typed, bool isSuggestion, Guid actorId, TakenQuotationNumber? staged, CancellationToken cancellationToken = default)
    {
        for (var attempt = 1; !await repository.TrySaveAsync(staged, cancellationToken); attempt++)
        {
            if (attempt == SaveAttempts) throw new AuthException(TakenCode, "Colleagues are saving quotations at this moment. Save again.", 409);
            staged = await StageAsync(request, quote, typed, isSuggestion, actorId, cancellationToken);
        }
    }

    public async Task<QuotationNumberFormatResponse> GetFormatAsync(Guid companyId, CancellationToken cancellationToken = default)
    {
        await EnsureCompanyAsync(companyId, cancellationToken);
        return await repository.GetFormatAsync(companyId, cancellationToken) is { } format
            ? await MapAsync(format, cancellationToken)
            : new QuotationNumberFormatResponse(null, null, false, 1, null, null);
    }

    public async Task<QuotationNumberFormatResponse> SaveFormatAsync(
        Guid companyId, SaveQuotationNumberFormatRequest request, Guid? actorId, CancellationToken cancellationToken = default)
    {
        await EnsureCompanyAsync(companyId, cancellationToken);
        var format = await repository.GetFormatAsync(companyId, cancellationToken) ?? QuotationNumberFormat.Create(companyId);
        format.Update(request.Pattern, request.StartAt, request.RestartsEachYear, request.MinDigits, actorId, InvoiceCalendar.Today());
        await repository.SaveFormatAsync(format, cancellationToken);
        return await MapAsync(format, cancellationToken);
    }

    private async Task<QuotationNumberFormatResponse> MapAsync(QuotationNumberFormat format, CancellationToken cancellationToken) => new(
        format.Pattern, format.StartAt, format.RestartsEachYear, format.MinDigits,
        await NextAsync(format, await repository.ListAsync(format.ManagerId, cancellationToken), cancellationToken), format.UpdatedAt);

    private async Task<string?> NextAsync(Guid companyId, CancellationToken cancellationToken) =>
        await repository.GetFormatAsync(companyId, cancellationToken) is { } format
            ? await NextAsync(format, await repository.ListAsync(companyId, cancellationToken), cancellationToken)
            : null;

    private async Task<string> NextAsync(QuotationNumberFormat format, IReadOnlyList<TakenNumberRow> rows, CancellationToken cancellationToken)
    {
        var today = InvoiceCalendar.Today();
        var taken = rows.Where(row => row.Sequence is not null).Select(row => (row.Sequence!.Value, row.SequenceYear)).ToList();
        while (true)
        {
            var next = format.NextFree(taken, today);
            var number = format.Render(next, today);
            // A number saved while the format was being changed has no place in the sequence yet: skip it too.
            if (await repository.FindAsync(format.ManagerId, TakenQuotationNumber.KeyOf(number), cancellationToken) is null) return number;
            taken.Add((next, today.Year));
        }
    }

    private async Task<AuthException> TakenAsync(TakenQuotationNumber holder, string? next, CancellationToken cancellationToken)
    {
        var who = await NameAsync(holder, cancellationToken) ?? "a colleague";
        var when = InvoiceCalendar.Of(holder.TakenAt).ToString("d MMM yyyy", CultureInfo.InvariantCulture);
        return new AuthException(
            TakenCode,
            $"{holder.Number} was already used by {who} on {when}. " + (next is null ? "Enter another number." : $"The next free number is {next}."),
            409);
    }

    private async Task<string?> NameAsync(TakenQuotationNumber holder, CancellationToken cancellationToken) =>
        holder.TakenById is Guid id ? (await userRepository.GetFullNamesAsync([id], cancellationToken)).GetValueOrDefault(id) : null;

    private async Task EnsureCompanyAsync(Guid companyId, CancellationToken cancellationToken)
    {
        if (companies is not null && await companies.GetByIdAsync(companyId, cancellationToken: cancellationToken) is null)
            throw new KeyNotFoundException("Company was not found.");
    }
}
