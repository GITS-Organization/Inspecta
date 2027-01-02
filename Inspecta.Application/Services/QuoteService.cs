using Inspecta.Application.Contracts;
using Inspecta.Application.Contracts.Quotations;
using Inspecta.Application.Contracts.Requests;
using Inspecta.Application.Exceptions;
using Inspecta.Application.Interfaces;
using Inspecta.Application.Pdf;
using Inspecta.Application.Pdf.Models;
using Inspecta.Domain.Entities;
using Inspecta.Domain.Enums;

namespace Inspecta.Application.Services;

public sealed class QuoteService(
    IQuoteRepository quoteRepository,
    IRequestRepository requestRepository,
    IPdfGenerator pdfGenerator,
    IQuoteDeliveryService deliveryService,
    IOutboundEmailRepository outboundEmailRepository,
    IUserRepository userRepository,
    IRequestEquipmentRegistrar? equipmentRegistrar = null,
    ICompanyBrandingProvider? companyBranding = null,
    IClientReplyRepository? clientReplies = null,
    IInvoiceRepository? invoiceRepository = null,
    IQuotationContentProvider? quotationContent = null,
    QuotationNumberService? numbers = null) : IQuoteService
{
    private readonly QuoteDraftBuilder drafts = new(requestRepository, companyBranding);

    public async Task<IReadOnlyList<QuoteResponse>> ListAsync(
        Guid requestId,
        Guid actorId,
        string role,
        CancellationToken cancellationToken = default)
    {
        var request = await LoadRequestAsync(requestId, actorId, role, tracking: false, manage: false, cancellationToken);
        var canManage = RequestAccess.CanManageQuotes(request, actorId, role);
        var emails = await outboundEmailRepository.ListForRequestAsync(requestId, cancellationToken);
        var replies = await RepliesAsync(requestId, canManage, cancellationToken);
        var quotes = new List<QuoteResponse>();
        foreach (var quote in await quoteRepository.ListForRequestAsync(requestId, cancellationToken))
            quotes.Add(Map(quote, canManage, emails, await ClientDetailsAsync(quote, request, cancellationToken), request, quote.IsCurrent ? replies : null));
        return quotes;
    }

    public async Task<IReadOnlyList<QuoteSummaryResponse>> ListVisibleAsync(
        Guid actorId,
        string role,
        QuoteListQuery query,
        CancellationToken cancellationToken = default)
    {
        // An inspector only gets the accepted quotations of their own jobs, without any price.
        var isInspector = role == "inspector";
        var pageSize = Math.Clamp(query.PageSize, 1, QuoteListQuery.MaxPageSize);
        var page = Math.Max(query.Page, 1);
        var (createdFrom, createdUntil) = DateRange.Bounds(query.From, query.To);
        var filter = isInspector
            ? new QuoteListFilter(
                InspectorId: actorId,
                Open: false,
                Accepted: true,
                Search: string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim(),
                Skip: (page - 1) * pageSize,
                Take: pageSize)
            : new QuoteListFilter(
            CoordinatorId: role == "coordinator" ? actorId : null,
            ManagerId: role == "admin" ? query.ManagerId : null,
            InspectorId: query.InspectorId,
            Assigned: query.Assigned,
            Open: query.Stage switch
            {
                QuoteStage.Draft or QuoteStage.Sent => true,
                QuoteStage.Accepted or QuoteStage.Rejected => false,
                _ => null
            },
            Sent: query.Stage switch
            {
                QuoteStage.Draft => false,
                QuoteStage.Sent => true,
                _ => null
            },
            Accepted: query.Stage switch
            {
                QuoteStage.Accepted => true,
                QuoteStage.Rejected => false,
                _ => null
            },
            CurrentOnly: !query.IncludeSuperseded,
            Search: string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim(),
            Skip: (page - 1) * pageSize,
            Take: pageSize);
        filter = filter with { CreatedFrom = createdFrom, CreatedUntil = createdUntil, LeaveOutStandIns = !isInspector && query.Stage is null };
        if (query.WorkDoneNotSent && !isInspector)
            filter = filter with { Open = true, Sent = false, Accepted = null, RequestStatuses = QuotationQueues.Statuses(QuotationQueue.Certify) };
        return await ListSummariesAsync(filter, actorId, role, cancellationToken);
    }

    public async Task<IReadOnlyList<QuoteSummaryResponse>> ListQueueAsync(
        Guid actorId,
        string role,
        QuotationQueue? queue,
        QuotationQueueQuery query,
        CancellationToken cancellationToken = default)
    {
        // Same visibility as the quotation list; the queue only adds which accepted quotations are returned.
        var pageSize = Math.Clamp(query.PageSize, 1, QuoteListQuery.MaxPageSize);
        var page = Math.Max(query.Page, 1);
        var isInspector = role == "inspector";
        var (queueFrom, queueUntil) = DateRange.Bounds(query.From, query.To);
        var filter = new QuoteListFilter(
            CoordinatorId: role == "coordinator" ? actorId : null,
            ManagerId: role == "admin" ? query.ManagerId : null,
            InspectorId: isInspector ? actorId : query.InspectorId,
            // The jobs waiting for review are the reviewer's own; the other tabs show the whole company as before.
            ReviewerId: role == "technical_manager" && queue == QuotationQueue.Review ? actorId : null,
            Open: false,
            Accepted: true,
            Search: string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim(),
            Skip: (page - 1) * pageSize,
            Take: pageSize,
            RequestStatuses: queue is { } one
                ? QuotationQueues.Statuses(one)
                : QuotationQueues.AllStatuses,
            CreatedFrom: queueFrom,
            CreatedUntil: queueUntil);
        return await ListSummariesAsync(filter, actorId, role, cancellationToken);
    }

    private async Task<IReadOnlyList<QuoteSummaryResponse>> ListSummariesAsync(
        QuoteListFilter filter,
        Guid actorId,
        string role,
        CancellationToken cancellationToken)
    {
        var isInspector = role == "inspector";
        var quotes = (await quoteRepository.ListAsync(filter, cancellationToken))
            .Where(quote => quote.Request is not null)
            .ToArray();
        var certificateStates = await quoteRepository.ListCertificateStatesAsync(
            quotes.Select(quote => quote.Request!.Id).Distinct().ToArray(), cancellationToken);
        var inspectorNames = await userRepository.GetFullNamesAsync(
            quotes.Select(quote => quote.Request!.InspectorId).Concat(quotes.Select(quote => quote.Request!.ReviewerId)).OfType<Guid>().Distinct().ToArray(), cancellationToken);

        return quotes
            .Select(quote => MapSummary(
                quote,
                quote.Request!,
                !isInspector && RequestAccess.CanManageQuotes(quote.Request!, actorId, role),
                showPrices: !isInspector,
                quote.Request!.InspectorId is Guid id && inspectorNames.TryGetValue(id, out var name) ? name : null,
                quote.Request!.ReviewerId is Guid reviewerId && inspectorNames.TryGetValue(reviewerId, out var reviewerName) ? reviewerName : null,
                certificateStates.TryGetValue(quote.Request!.Id, out var states) ? states : null))
            .ToArray();
    }

    // How far the certificates of an assigned job are; not shown before the job is given to an inspector.
    private static Contracts.Certificates.MachineProgress? CertificateProgressOf(InspectionRequest request, IReadOnlyList<CertificateState>? loaded)
    {
        if (QuotationQueues.Of(request.Status) is not (QuotationQueue.Assigned or QuotationQueue.Certify)) return null;
        // The list reads only the states of the certificates; a repository that already put the certificates on the request is read as before.
        var certificates = loaded ?? request.Certificates.Select(CertificateState.Of).ToArray();
        var states = request.Items
            .Select(item => MachineInspectionService.StatusOf(certificates.SingleOrDefault(value => value.RequestItemId == item.Id)))
            .ToArray();
        return new Contracts.Certificates.MachineProgress(
            states.Length,
            states.Count(state => state is Contracts.Certificates.MachineStatus.Submitted or Contracts.Certificates.MachineStatus.Approved or Contracts.Certificates.MachineStatus.Delivered),
            states.Count(state => state is Contracts.Certificates.MachineStatus.Approved or Contracts.Certificates.MachineStatus.Delivered),
            states.Count(state => state == Contracts.Certificates.MachineStatus.Delivered));
    }

    private static QuoteSummaryResponse MapSummary(
        Quote quote,
        InspectionRequest request,
        bool canManage,
        bool showPrices,
        string? inspectorName,
        string? reviewerName,
        IReadOnlyList<CertificateState>? certificateStates = null)
    {
        var items = quote.GetItems();
        return new QuoteSummaryResponse(
            quote.Id,
            quote.RequestId,
            quote.Version,
            quote.Status switch
            {
                QuoteStatus.Accepted => QuoteStage.Accepted,
                QuoteStatus.Rejected => QuoteStage.Rejected,
                _ => quote.IsSent ? QuoteStage.Sent : QuoteStage.Draft
            },
            quote.Status,
            request.Status,
            quote.QuotationNumber,
            quote.ProposalNumber,
            quote.ClientName ?? request.ClientName,
            request.Location,
            showPrices ? quote.AmountPiastres : null,
            items.Where(item => item.IsMachine).Sum(item => item.Quantity),
            showPrices ? quote.GetUnpricedItems().Count : 0,
            quote.ValidUntil,
            quote.IsExpired,
            quote.IsCurrent,
            canManage && quote.IsEditable,
            quote.SentAt,
            quote.CreatedAt,
            quote.UpdatedAt,
            request.InspectorId,
            inspectorName,
            request.ScheduledAt,
            // The queue and its progress belong to the quotation that carries the job; a man day's draft beside it is in none.
            quote.Status == QuoteStatus.Accepted ? QuotationQueues.Of(request.Status) : null,
            quote.Status == QuoteStatus.Accepted ? CertificateProgressOf(request, certificateStates) : null,
            request.HasUnreadClientReply,
            request.Kind,
            request.ReviewerId,
            reviewerName,
            showPrices ? quote.Currency : null,
            quote.IsEditable && QuotationQueues.Of(request.Status) == QuotationQueue.Certify);
    }

    public async Task<QuoteResponse> GetAsync(
        Guid requestId,
        Guid quoteId,
        Guid actorId,
        string role,
        CancellationToken cancellationToken = default)
    {
        var request = await LoadRequestAsync(requestId, actorId, role, tracking: false, manage: false, cancellationToken);
        var quote = await LoadQuoteAsync(requestId, quoteId, cancellationToken);
        return await MapAsync(quote, request, RequestAccess.CanManageQuotes(request, actorId, role), cancellationToken);
    }

    // A sent quotation waits for the client in one of these: the first offer, a counter offer, or after the client answered.
    private static bool IsWaitingForClient(JobStatus status) =>
        status is JobStatus.QuoteSent or JobStatus.CounterOfferSent or JobStatus.ClientCountered;

    // The first offer is quote_sent; a revision (the second or later) is a counter offer.
    private static JobStatus SentStatusOf(Quote quote) => quote.Version > 1 ? JobStatus.CounterOfferSent : JobStatus.QuoteSent;

    // The quotation of a man day has its own state (see InspectionRequest.QuotationIsSeparate): the three below read it from the quotation and leave
    // the job where it is. Every other request moves together with its quotation.
    private static bool CanPrepare(InspectionRequest request) => request.QuotationIsSeparate || request.Status == JobStatus.QuoteDraft;

    private static bool IsWaiting(InspectionRequest request, Quote quote) =>
        request.QuotationIsSeparate ? quote is { Status: QuoteStatus.Open, IsSent: true } : IsWaitingForClient(request.Status);

    private static void Move(InspectionRequest request, JobStatus status, Guid actorId, string? note = null)
    {
        if (!request.QuotationIsSeparate) request.TransitionTo(status, actorId, note);
    }

    /// <summary>
    /// What a new quotation of a man day goes on from: the one the client has now (replaced by the new one) or has refused, or nothing for the first.
    /// The placeholder of the job steps aside for it.
    /// </summary>
    private async Task<Quote?> PrepareSeparateAsync(IReadOnlyList<Quote> existing, CancellationToken cancellationToken)
    {
        var quotes = existing.Where(quote => quote is { IsPlaceholder: false, IsCurrent: true }).ToList();
        if (quotes.Any(quote => quote.Status == QuoteStatus.Accepted))
            throw new AuthException("already_accepted", "The client already accepted the quotation of this man day.", 409);

        if (existing.FirstOrDefault(quote => quote is { IsPlaceholder: true, Version: > 0 }) is { } placeholder)
            (await quoteRepository.GetByIdAsync(placeholder.Id, cancellationToken))?.StandBeside();

        var previous = quotes.MaxBy(quote => quote.Version) is { } latest ? await quoteRepository.GetByIdAsync(latest.Id, cancellationToken) : null;
        if (previous?.Status == QuoteStatus.Open) previous.Supersede();
        else if (previous?.Status == QuoteStatus.Rejected) previous.SupersedeRefused();
        return previous;
    }

    // The accepted quotation of a man day takes the place of the placeholder that kept the job in the queue.
    private async Task ReplacePlaceholderAsync(InspectionRequest request, Quote accepted, CancellationToken cancellationToken)
    {
        if (!request.QuotationIsSeparate) return;
        foreach (var placeholder in (await quoteRepository.ListForRequestAsync(request.Id, cancellationToken)).Where(quote => quote is { IsPlaceholder: true, IsCurrent: true }))
            (await quoteRepository.GetByIdAsync(placeholder.Id, cancellationToken))?.GiveWayTo(accepted);
    }

    /// <summary>
    /// Opens a quotation. From a sent, still open quotation this is a counter offer: a new revision that starts with
    /// the previous prices and replaces it. A man day can get its quotation at any stage of the job.
    /// </summary>
    public async Task<QuoteResponse> CreateAsync(
        Guid requestId,
        Guid actorId,
        string role,
        CreateQuoteRequest createRequest,
        CancellationToken cancellationToken = default)
    {
        var request = await LoadRequestAsync(requestId, actorId, role, tracking: true, manage: true, cancellationToken);
        if (!request.QuotationIsSeparate && request.Status is not (JobStatus.RequestReceived or JobStatus.QuoteDraft) && !IsWaitingForClient(request.Status))
            throw new InvalidOperationException("A quote can only be prepared for a new request, or revised while the client has not answered.");

        var existingQuotes = await quoteRepository.ListForRequestAsync(requestId, cancellationToken);
        if (existingQuotes.Any(quote => quote.IsEditable))
            throw new InvalidOperationException("This request already has a quotation being prepared.");

        if (request.QuotationIsSeparate && existingQuotes.LastOrDefault(quote => quote is { IsNotNeeded: true, IsCurrent: true }) is { } closed)
        {
            var reopened = await LoadQuoteAsync(requestId, closed.Id, cancellationToken);
            reopened.OpenAgain();
            await quoteRepository.SaveAsync(cancellationToken);
            return await MapAsync(reopened, request, canManage: true, cancellationToken);
        }

        Quote? previous = null;
        if (request.QuotationIsSeparate)
            previous = await PrepareSeparateAsync(existingQuotes, cancellationToken);
        else if (IsWaitingForClient(request.Status))
        {
            var latest = existingQuotes.OrderBy(quote => quote.Version).LastOrDefault();
            previous = latest is null ? null : await quoteRepository.GetByIdAsync(latest.Id, cancellationToken);
            if (previous is null || previous.Status != QuoteStatus.Open || !previous.IsSent || !previous.IsCurrent)
                throw new InvalidOperationException("Only the current open quotation can be revised.");
            previous.Supersede();
        }

        if (request.Status != JobStatus.QuoteDraft)
            Move(request, JobStatus.QuoteDraft, actorId);

        var quote = await drafts.BuildAsync(request, existingQuotes, previous, createRequest.ValidForDays, actorId, cancellationToken);
        await quoteRepository.AddAsync(quote, cancellationToken);
        return await MapAsync(quote, request, canManage: true, cancellationToken);
    }

    /// <summary>
    /// The client's reply needs nothing from the coordinator (a thank-you, a question already answered): it is cleared and the request goes back
    /// to waiting for the client (<c>quote_sent</c>, or <c>counter_offer_sent</c> for a revision).
    /// </summary>
    public async Task<QuoteResponse> DismissClientReplyAsync(Guid requestId, Guid quoteId, Guid actorId, string role, CancellationToken cancellationToken = default)
    {
        var request = await LoadRequestAsync(requestId, actorId, role, tracking: true, manage: true, cancellationToken);
        var quote = await LoadQuoteAsync(requestId, quoteId, cancellationToken);
        var pending = clientReplies is null ? [] : await clientReplies.ListForRequestAsync(requestId, cancellationToken);
        if (request.Status != JobStatus.ClientCountered && !request.HasUnreadClientReply && pending.Count == 0)
            throw new InvalidOperationException("There is no reply from the client to dismiss.");

        var current = (await quoteRepository.ListForRequestAsync(requestId, cancellationToken))
            .Where(item => item.IsSent && item.IsCurrent && item.Status == QuoteStatus.Open)
            .OrderBy(item => item.Version)
            .LastOrDefault();
        request.DismissClientReply(actorId, current is null ? JobStatus.QuoteSent : SentStatusOf(current));
        await ClearRepliesAsync(request, cancellationToken);
        await quoteRepository.SaveAsync(cancellationToken);
        return await MapAsync(quote, request, canManage: true, cancellationToken);
    }

    public async Task<QuoteResponse> CloseAsNotNeededAsync(Guid requestId, Guid quoteId, Guid actorId, string role, CancellationToken cancellationToken = default)
    {
        var request = await LoadRequestAsync(requestId, actorId, role, tracking: true, manage: true, cancellationToken);
        var quote = await LoadQuoteAsync(requestId, quoteId, cancellationToken);
        if (!request.QuotationIsSeparate || !quote.IsEditable)
            throw new AuthException("not_a_man_day_draft", "Only the quotation of a man day that was not sent yet can be closed as not needed.", 409);

        quote.Reject(Quote.NotNeededReason);
        await ClearRepliesAsync(request, cancellationToken);
        await quoteRepository.SaveAsync(cancellationToken);
        return await MapAsync(quote, request, canManage: true, cancellationToken);
    }

    /// <summary>
    /// Takes a sent quotation back to the quotations being prepared, by hand (for example after the price was talked over by phone): a new
    /// revision that starts with its prices and replaces it, and the request goes back to <c>quote_draft</c>. The revision that was sent stays as it was.
    /// </summary>
    public async Task<QuoteResponse> ReopenAsync(Guid requestId, Guid quoteId, Guid actorId, string role, CancellationToken cancellationToken = default)
    {
        var request = await LoadRequestAsync(requestId, actorId, role, tracking: true, manage: true, cancellationToken);
        var sent = await LoadQuoteAsync(requestId, quoteId, cancellationToken);
        if (!IsWaiting(request, sent) || sent.Status != QuoteStatus.Open || !sent.IsSent || !sent.IsCurrent)
            throw new InvalidOperationException("Only the current sent quotation, while the client has not accepted or rejected it, can be taken back.");

        var existingQuotes = await quoteRepository.ListForRequestAsync(requestId, cancellationToken);
        if (existingQuotes.Any(quote => quote.IsEditable))
            throw new InvalidOperationException("This request already has a quotation being prepared.");

        sent.Supersede();
        Move(request, JobStatus.QuoteDraft, actorId);
        var quote = await drafts.BuildAsync(request, existingQuotes, sent, null, actorId, cancellationToken);
        await quoteRepository.AddAsync(quote, cancellationToken);
        return await MapAsync(quote, request, canManage: true, cancellationToken);
    }

    /// <summary>
    /// Saves the request screen and opens the quotation in the same transaction. The quotation is created from the saved
    /// items, or, when a draft already exists, refreshed from them keeping its prices. The request must be complete.
    /// </summary>
    public async Task<RequestResponse> SaveRequestAndPrepareQuotationAsync(
        Guid requestId,
        Guid actorId,
        string role,
        UpdateRequestDetailsRequest details,
        CancellationToken cancellationToken = default)
    {
        var request = await LoadRequestAsync(requestId, actorId, role, tracking: true, manage: true, cancellationToken);
        if (request.CoordinatorId != actorId)
            throw new AuthException("forbidden", "Only the coordinator that owns the request can edit it.", 403);

        var clientBefore = request.ClientId;
        var changes = await new RequestDetailsEditor(requestRepository, equipmentRegistrar).ApplyAsync(request, details, cancellationToken);
        var missing = request.GetMissingFields();

        // Left to the server, the quotation opens as soon as the request is complete and a real request; until then it is a plain save.
        if (details.PrepareQuotation is null && (missing.Count > 0 || request.Triage != RequestTriage.Request))
        {
            await requestRepository.SaveRevisionAsync(request, changes, cancellationToken);
            return RequestResponseMapper.Map(request);
        }

        if (missing.Count > 0)
            throw new AuthException(
                "request_incomplete",
                $"Complete the request before preparing the quotation. Missing: {string.Join(", ", missing)}.",
                409);

        var existingQuotes = await quoteRepository.ListForRequestAsync(request.Id, cancellationToken);
        var draftId = existingQuotes.FirstOrDefault(quote => quote.IsEditable)?.Id;
        var draft = draftId is Guid id ? await quoteRepository.GetByIdAsync(id, cancellationToken) : null;
        if (draft is not null)
        {
            RefreshDraftItems(draft, request);
            // What was typed for one client is not printed for another.
            if (clientBefore is not null && request.ClientId != clientBefore) draft.SetClientDetails(string.Empty, string.Empty, string.Empty);
        }
        else
        {
            if (request.Status != JobStatus.QuoteDraft)
                request.TransitionTo(JobStatus.QuoteDraft, actorId);
            draft = await drafts.BuildAsync(request, existingQuotes, null, null, actorId, cancellationToken);
        }

        // One save for the request, its item changes, the new machines and the quotation.
        requestRepository.StageRevision(changes);
        if (draftId is null) await quoteRepository.AddAsync(draft, cancellationToken);
        else await quoteRepository.SaveAsync(cancellationToken);

        return RequestResponseMapper.Map(request) with { Quotation = await MapAsync(draft, request, canManage: true, cancellationToken) };
    }

    private static void RefreshDraftItems(Quote draft, InspectionRequest request) => draft.SetDraftDetails(
        QuoteDraftBuilder.LinesOf(draft, request),
        draft.Message,
        QuoteDraftBuilder.Summarize(request),
        string.IsNullOrWhiteSpace(request.ClientName) ? null : request.ClientName);

    public async Task<QuoteResponse> UpdateAsync(
        Guid requestId,
        Guid quoteId,
        Guid actorId,
        string role,
        UpdateQuoteRequest update,
        CancellationToken cancellationToken = default)
    {
        var request = await LoadRequestAsync(requestId, actorId, role, tracking: true, manage: true, cancellationToken);
        var quote = await LoadQuoteAsync(requestId, quoteId, cancellationToken);
        if (!quote.IsEditable)
            throw new InvalidOperationException("Only an open quote that was not sent can be edited.");
        if (!CanPrepare(request))
            throw new InvalidOperationException("The request is not in the quote drafting stage.");

        // Checked first, so a wrong discount changes nothing.
        if (update.DiscountPercent is { } discount) Quote.ValidateDiscount(discount);
        if (update.VatPercent is { } vat) Quote.ValidateVat(vat);
        if (update.Table is null && quote.HasPricingTable)
            throw new AuthException(
                "pricing_table_used", "This quotation has a written pricing table. Reload the page to edit it: this older screen would erase it.", 409);
        if (update.Table is null && request.QuotationIsSeparate)
            throw new AuthException(
                "pricing_table_required", "The quotation of a man day is written in the pricing table. This older screen cannot save it.", 409);
        var table = update.Table is null ? null : PricingTableMapper.Read(update.Table, quote, request);
        var items = table?.Items ?? PricedLines(request, update);
        var shown = await ClientDetailsAsync(quote, request, cancellationToken);
        // An empty box (the number not typed yet) keeps what is there; it never clears a number. Taken first: a number a colleague has changes nothing.
        var typedNumber = string.IsNullOrWhiteSpace(update.ProposalNumber) ? null : update.ProposalNumber;
        var staged = typedNumber is null || numbers is null
            ? null
            : await numbers.StageAsync(request, quote, typedNumber, update.ProposalNumberIsSuggested is true, actorId, cancellationToken);
        quote.SetDraftDetails(
            items,
            update.Message,
            QuoteDraftBuilder.Summarize(request),
            string.IsNullOrWhiteSpace(request.ClientName) ? null : request.ClientName,
            update.Notes,
            update.ScopeOfWork,
            update.ValidForDays,
            update.ContactName);
        if (table is not null)
        {
            quote.SetPricingHeadings(table.Headings);
            quote.SetCurrency(table.Currency);
        }

        if (update.DiscountPercent is { } percent)
            quote.SetDiscount(percent);
        if (update.VatPercent is { } vatPercent)
            quote.SetVat(vatPercent);
        if (typedNumber is not null && numbers is null)
            quote.SetProposalNumber(typedNumber);
        // Left out keeps what is typed; an empty box clears it and the automatic subject is printed again.
        if (update.Subject is not null || update.HeaderTitle is not null)
            quote.SetTitles(update.Subject, update.HeaderTitle);
        quote.SetClientDetails(
            Changed(update.ClientPhone, shown?.Phone), Changed(update.ClientEmail, shown?.Email), Changed(update.ClientAddress, shown?.Address));

        if (typedNumber is not null && numbers is not null)
            await numbers.SaveAsync(request, quote, typedNumber, update.ProposalNumberIsSuggested is true, actorId, staged, cancellationToken);
        else await quoteRepository.SaveAsync(cancellationToken);
        var replaced = typedNumber?.Trim() is { } asked && asked != quote.ProposalNumber ? asked : null;
        return await MapAsync(quote, request, canManage: true, cancellationToken) with { ProposalNumberReplaced = replaced };
    }

    public async Task<QuotationNumbersResponse> GetNumbersAsync(Guid requestId, Guid actorId, string role, CancellationToken cancellationToken = default)
    {
        var request = await LoadRequestAsync(requestId, actorId, role, tracking: false, manage: true, cancellationToken);
        return numbers is null ? new QuotationNumbersResponse(null, null, []) : await numbers.GetAsync(request, cancellationToken);
    }

    public async Task<QuotationNumberCheckResponse> CheckNumberAsync(
        Guid requestId, string number, Guid actorId, string role, CancellationToken cancellationToken = default)
    {
        var request = await LoadRequestAsync(requestId, actorId, role, tracking: false, manage: true, cancellationToken);
        return numbers is null ? new QuotationNumberCheckResponse(true, null, null, null) : await numbers.CheckAsync(request, number, cancellationToken);
    }

    // The last check before the client sees the number: a draft whose number was typed before numbers were registered takes it now, or is refused.
    private async Task TakeNumberAsync(InspectionRequest request, Quote quote, Guid actorId, CancellationToken cancellationToken)
    {
        if (numbers is null) return;
        var number = quote.ProposalNumber;
        if (await numbers.StageAsync(request, quote, number, isSuggestion: false, actorId, cancellationToken) is { } staged)
            await numbers.SaveAsync(request, quote, number, isSuggestion: false, actorId, staged, cancellationToken);
    }

    // A box sent back as it was shown is not typed: it keeps following the client's record and the person the offer is addressed to.
    private static string? Changed(string? sent, string? shown) =>
        sent is null || sent.ReplaceLineEndings("\n").Trim() == (shown ?? string.Empty).ReplaceLineEndings("\n").Trim() ? null : sent;

    public async Task<PdfFile> GetPdfAsync(
        Guid requestId,
        Guid quoteId,
        Guid actorId,
        string role,
        CancellationToken cancellationToken = default)
    {
        var request = await LoadRequestAsync(requestId, actorId, role, tracking: false, manage: false, cancellationToken);
        var quote = await LoadQuoteAsync(requestId, quoteId, cancellationToken);
        var coordinator = request.CoordinatorId is Guid coordinatorId
            ? await userRepository.GetByIdAsync(coordinatorId, cancellationToken)
            : null;
        var company = companyBranding is null ? null : await companyBranding.GetAsync(request.ManagerId, cancellationToken);
        // A sent quotation prints what it was sent with; a draft prints the company's content and the coordinator's signature as they are now.
        var print = quotationContent is null ? null : await quotationContent.ForQuoteAsync(quote, request, coordinator, company, cancellationToken);
        return pdfGenerator.Generate(QuotationPdfModelFactory.Create(
            quote, request, coordinator?.FullName ?? string.Empty, DateTimeOffset.UtcNow, company, print));
    }

    // What the quotation prints from the company and the coordinator right now, to be stored with it when it is sent. The PDF that is emailed
    // is drawn from the very same values, so what the client got is what every later download shows.
    private async Task<QuotationContentSnapshot?> CaptureContentAsync(Quote quote, InspectionRequest request, CancellationToken cancellationToken)
    {
        if (quotationContent is null) return null;
        var coordinator = request.CoordinatorId is Guid coordinatorId
            ? await userRepository.GetByIdAsync(coordinatorId, cancellationToken)
            : null;
        var company = companyBranding is null ? null : await companyBranding.GetAsync(request.ManagerId, cancellationToken);
        return await quotationContent.CaptureAsync(quote, request, coordinator, company, cancellationToken);
    }

    /// <summary>
    /// Replies with the offer (a first offer or a counter offer): the PDF is generated and emailed to the sender of the
    /// original request, and only after the mail server accepted it is the quotation marked as sent.
    /// </summary>
    public async Task<QuoteResponse> SendAsync(
        Guid requestId,
        Guid quoteId,
        Guid actorId,
        string role,
        SendQuoteEmailRequest? email = null,
        CancellationToken cancellationToken = default)
    {
        var request = await LoadRequestAsync(requestId, actorId, role, tracking: true, manage: true, cancellationToken);
        var quote = await LoadQuoteAsync(requestId, quoteId, cancellationToken);
        if (!quote.IsEditable)
            throw new InvalidOperationException("Only an open quote that was not sent can be sent.");
        if (!CanPrepare(request))
            throw new InvalidOperationException("The request is not in the quote drafting stage.");
        EnsureAllItemsPriced(quote);
        await TakeNumberAsync(request, quote, actorId, cancellationToken);

        // Delivery comes first: if it fails nothing about the quote or the request has changed yet.
        var content = await CaptureContentAsync(quote, request, cancellationToken);
        var delivered = await deliveryService.DeliverAsync(request, quote, OutboundEmailKind.Offer, ToDraft(email), cancellationToken, content);

        // What is kept is what the PDF in the email really printed: for an email an earlier attempt already sent (its save was lost) that is what that
        // email was drawn from, not a fresh capture of content that may have been edited since.
        quote.Send(delivered?.ContentSnapshotJson ?? content?.ToJson());
        Move(request, SentStatusOf(quote), actorId);

        // A new offer is out: what the client wrote about the previous one is cleared.
        await ClearRepliesAsync(request, cancellationToken);
        await quoteRepository.SaveAsync(cancellationToken);
        return await MapAsync(quote, request, canManage: true, cancellationToken);
    }

    /// <summary>
    /// The email that would carry the quotation PDF (the same one SendAsync or AcceptAsync sends), with the coordinator's edits
    /// applied. Sends nothing; says whether the Send button works and why not.
    /// </summary>
    public async Task<QuoteEmailPreviewResponse> PreviewEmailAsync(
        Guid requestId,
        Guid quoteId,
        string action,
        Guid actorId,
        string role,
        SendQuoteEmailRequest? email = null,
        CancellationToken cancellationToken = default)
    {
        var accepting = string.Equals(action, "accept", StringComparison.OrdinalIgnoreCase);
        if (!accepting && !string.Equals(action, "send", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Action must be 'send' or 'accept'.", nameof(action));
        var request = await LoadRequestAsync(requestId, actorId, role, tracking: false, manage: true, cancellationToken);
        var quote = await LoadQuoteAsync(requestId, quoteId, cancellationToken);

        var blockers = new List<string>();
        if (accepting)
        {
            if (quote.Status != QuoteStatus.Open || !quote.IsCurrent) blockers.Add("Only the current open quote can be accepted.");
            else if (quote.IsSent ? !IsWaiting(request, quote) : !CanPrepare(request)) blockers.Add("The request is not in the right stage to accept this quote.");
            else if (!quote.IsSent) AddUnpriced(quote, blockers);
        }
        else
        {
            if (!quote.IsEditable) blockers.Add("Only an open quote that was not sent can be sent.");
            else if (!CanPrepare(request)) blockers.Add("The request is not in the quote drafting stage.");
            else AddUnpriced(quote, blockers);
        }

        if (numbers is not null && quote is { IsEditable: true, HasProposalNumber: true }
            && await numbers.WhyRefusedAsync(request, quote.ProposalNumber, cancellationToken) is { } taken)
            blockers.Add(taken);

        var plan = await deliveryService.PlanAsync(request, quote, accepting ? OutboundEmailKind.Accept : OutboundEmailKind.Offer, ToDraft(email), cancellationToken);
        blockers.AddRange(plan.Blockers);
        return new QuoteEmailPreviewResponse(
            accepting ? "accept" : "send",
            plan.EmailEnabled,
            plan.ToAddress,
            plan.ToName,
            plan.Cc,
            plan.Subject,
            plan.Body,
            plan.FromAddress,
            plan.AttachmentName,
            $"/api/v1/requests/{requestId}/quotes/{quoteId}/pdf",
            plan.RepliesToOriginalEmail,
            plan.EmailEnabled ? null : "Email delivery is switched off: sending only changes the quotation, no email goes out.",
            blockers.Count == 0,
            blockers,
            plan.BodyHtml,
            plan.ExtraAttachmentNames,
            PricingTableMapper.Warnings(quote, request));
    }

    private static QuoteEmailDraft? ToDraft(SendQuoteEmailRequest? email) =>
        email is null ? null : new QuoteEmailDraft(email.SentTo, email.Cc, email.Subject, email.Message, ExtraEmailAttachments.Decode(email.Attachments));

    private const string MissingNumber = "Enter the quotation number first.";

    private static void AddUnpriced(Quote quote, List<string> blockers)
    {
        if (!quote.HasProposalNumber) blockers.Add(MissingNumber);
        blockers.AddRange(PricingTableMapper.Problems(quote));
    }

    /// <summary>
    /// Turns the request down with a reason, from any stage before acceptance. The open quotation, if there is one, is closed as
    /// rejected too (even if it was never sent). No email is sent.
    /// </summary>
    public async Task<RequestResponse> RejectRequestAsync(
        Guid requestId,
        Guid actorId,
        string role,
        RejectRequestRequest rejection,
        CancellationToken cancellationToken = default)
    {
        var request = await LoadRequestAsync(requestId, actorId, role, tracking: true, manage: true, cancellationToken);
        if (string.IsNullOrWhiteSpace(rejection.Reason))
            throw new ArgumentException("A rejection reason is required.");

        // The request transition validates the stage (and that the email was confirmed) before anything else changes.
        request.TransitionTo(JobStatus.QuoteRejected, actorId, rejection.Reason);
        await ClearRepliesAsync(request, cancellationToken);
        var open = (await quoteRepository.ListForRequestAsync(requestId, cancellationToken))
            .FirstOrDefault(quote => quote.Status == QuoteStatus.Open && quote.IsCurrent);
        if (open is not null)
            (await quoteRepository.GetByIdAsync(open.Id, cancellationToken))?.Reject(rejection.Reason);

        await quoteRepository.SaveAsync(cancellationToken);
        return RequestResponseMapper.Map(request);
    }

    /// <summary>
    /// Accepts the request: the quotation is closed as accepted, and its PDF is emailed to the sender of the original
    /// request. Works on a draft (which is sent at the same time) and on a quotation that was already sent.
    /// </summary>
    public async Task<QuoteResponse> AcceptAsync(
        Guid requestId,
        Guid quoteId,
        Guid actorId,
        string role,
        SendQuoteEmailRequest? email = null,
        CancellationToken cancellationToken = default)
    {
        var request = await LoadRequestAsync(requestId, actorId, role, tracking: true, manage: true, cancellationToken);
        var quote = await LoadQuoteAsync(requestId, quoteId, cancellationToken);
        if (quote.Status != QuoteStatus.Open || !quote.IsCurrent)
            throw new InvalidOperationException("Only the current open quote can be accepted.");
        if (quote.IsSent ? !IsWaiting(request, quote) : !CanPrepare(request))
            throw new InvalidOperationException("The request is not in the right stage to accept this quote.");
        if (!quote.IsSent)
        {
            EnsureAllItemsPriced(quote);
            await TakeNumberAsync(request, quote, actorId, cancellationToken);
        }

        // A draft that is accepted is sent at the same time, so it is kept with what the email carried; one already sent keeps what it was sent with.
        var content = quote.IsSent ? null : await CaptureContentAsync(quote, request, cancellationToken);
        var delivered = await deliveryService.DeliverAsync(request, quote, OutboundEmailKind.Accept, ToDraft(email), cancellationToken, content);

        if (!quote.IsSent)
        {
            quote.Send(delivered?.ContentSnapshotJson ?? content?.ToJson());
            Move(request, SentStatusOf(quote), actorId);
        }

        quote.RecordClientDecision(QuoteStatus.Accepted);
        await AddInvoiceAsync(request, quote, actorId, cancellationToken);
        await ReplacePlaceholderAsync(request, quote, cancellationToken);
        Move(request, JobStatus.Unassigned, actorId);
        await ClearRepliesAsync(request, cancellationToken);
        await quoteRepository.SaveAsync(cancellationToken);
        return await MapAsync(quote, request, canManage: true, cancellationToken);
    }

    /// <summary>Records the outcome of a sent quotation (accepted or rejected) without sending any email.</summary>
    public async Task<QuoteResponse> RecordDecisionAsync(
        Guid requestId,
        Guid quoteId,
        Guid actorId,
        string role,
        QuoteDecisionRequest decision,
        CancellationToken cancellationToken = default)
    {
        var request = await LoadRequestAsync(requestId, actorId, role, tracking: true, manage: true, cancellationToken);
        var quote = await LoadQuoteAsync(requestId, quoteId, cancellationToken);
        quote.RecordClientDecision(decision.Decision, decision.Note);
        var status = decision.Decision switch
        {
            QuoteStatus.Accepted => JobStatus.Unassigned,
            QuoteStatus.Rejected => JobStatus.QuoteRejected,
            _ => throw new ArgumentException("Decision must be accepted or rejected.", nameof(decision))
        };
        if (decision.Decision == QuoteStatus.Accepted)
        {
            await AddInvoiceAsync(request, quote, actorId, cancellationToken);
            await ReplacePlaceholderAsync(request, quote, cancellationToken);
        }

        Move(request, status, actorId, decision.Note);
        await ClearRepliesAsync(request, cancellationToken);
        await quoteRepository.SaveAsync(cancellationToken);
        return await MapAsync(quote, request, canManage: true, cancellationToken);
    }

    // The invoice of an accepted quotation, added to the same unit of work as the acceptance. One per quotation; nothing for a quotation without a price.
    private async Task AddInvoiceAsync(InspectionRequest request, Quote quote, Guid actorId, CancellationToken cancellationToken)
    {
        if (invoiceRepository is null || await invoiceRepository.GetByQuoteIdAsync(quote.Id, cancellationToken) is not null) return;
        var invoice = Invoice.CreateFor(quote, request, actorId, InvoiceCalendar.Of(quote.ClientRespondedAt ?? DateTimeOffset.UtcNow));
        if (invoice is not null) await invoiceRepository.AddAsync(invoice, cancellationToken);
    }

    /// <summary>Loads the request when the actor may see it, and, for changes, when they may manage its quotes.</summary>
    private async Task<InspectionRequest> LoadRequestAsync(
        Guid requestId,
        Guid actorId,
        string role,
        bool tracking,
        bool manage,
        CancellationToken cancellationToken)
    {
        var request = await requestRepository.GetByIdAsync(requestId, tracking, cancellationToken);
        if (request is null || !RequestAccess.IsVisible(request, actorId, role))
            throw new KeyNotFoundException("Request was not found.");
        if (manage && !RequestAccess.CanManageQuotes(request, actorId, role))
            throw new AuthException("forbidden", "Only the coordinator that owns the request can change its quotes.", 403);
        return request;
    }

    private async Task<Quote> LoadQuoteAsync(Guid requestId, Guid quoteId, CancellationToken cancellationToken)
    {
        var quote = await quoteRepository.GetByIdAsync(quoteId, cancellationToken);
        return quote is null || quote.RequestId != requestId
            ? throw new KeyNotFoundException("Quote was not found for this request.")
            : quote;
    }

    private static void EnsureAllItemsPriced(Quote quote)
    {
        if (!quote.HasProposalNumber) throw new ArgumentException(MissingNumber);
        if (PricingTableMapper.Problems(quote) is { Count: > 0 } problems) throw new ArgumentException(string.Join(" ", problems));
    }

    // The earlier way to save: one price for each item of the request.
    private static IReadOnlyList<QuoteItem> PricedLines(InspectionRequest request, UpdateQuoteRequest update)
    {
        var prices = MatchPricesToRequestItems(request, update.Items ?? throw new ArgumentException("Send the pricing table, or the price of every item."));
        return QuoteDraftBuilder.QuoteLines(request, item => prices[item.Id], update.ManDayPricePiastres);
    }

    // Every request item must be priced exactly once, and nothing else may appear.
    private static Dictionary<Guid, long?> MatchPricesToRequestItems(
        InspectionRequest request,
        IReadOnlyList<UpdateQuoteItem> submitted)
    {
        var duplicates = submitted.GroupBy(item => item.RequestItemId).Where(group => group.Count() > 1).Select(group => group.Key).ToList();
        if (duplicates.Count > 0)
            throw new ArgumentException($"Each item can only appear once: {string.Join(", ", duplicates)}.");

        var requestItemIds = request.Items.Select(item => item.Id).ToHashSet();
        var unknown = submitted.Where(item => !requestItemIds.Contains(item.RequestItemId)).Select(item => item.RequestItemId).ToList();
        if (unknown.Count > 0)
            throw new ArgumentException($"These items do not belong to the request: {string.Join(", ", unknown)}.");

        var missing = request.Items.Where(item => submitted.All(line => line.RequestItemId != item.Id)).ToList();
        if (missing.Count > 0)
            throw new ArgumentException(
                "Every item of the request must be in the quotation. Missing: " +
                string.Join(", ", missing.Select(item => $"{item.Name} ({item.Id})")) + ".");

        return submitted.ToDictionary(item => item.RequestItemId, item => item.UnitPricePiastres);
    }

    private async Task<QuoteResponse> MapAsync(Quote quote, InspectionRequest request, bool canManage, CancellationToken cancellationToken) =>
        Map(
            quote,
            canManage,
            await outboundEmailRepository.ListForRequestAsync(quote.RequestId, cancellationToken),
            await ClientDetailsAsync(quote, request, cancellationToken),
            request,
            quote.IsCurrent ? await RepliesAsync(quote.RequestId, canManage, cancellationToken) : null);

    private async Task<QuoteClientDetails?> ClientDetailsAsync(Quote quote, InspectionRequest request, CancellationToken cancellationToken) =>
        quotationContent is not null && await quotationContent.ClientDetailsAsync(quote, request, cancellationToken) is { } client
            ? new QuoteClientDetails(client.Phone, client.Email, client.Address)
            : null;

    // What the client wrote back since the last offer went out; only the people who manage the quotations see it.
    private async Task<IReadOnlyList<ClientReplyResponse>> RepliesAsync(Guid requestId, bool canManage, CancellationToken cancellationToken)
    {
        if (!canManage || clientReplies is null) return [];
        return (await clientReplies.ListForRequestAsync(requestId, cancellationToken)).Select(MapReply).ToArray();
    }

    private static ClientReplyResponse MapReply(ClientReply reply) => new(
        reply.Id,
        reply.QuoteId,
        reply.FromAddress,
        reply.FromName,
        reply.Subject,
        reply.SentAt ?? reply.ReceivedAt,
        EmailTextCleaner.NewText(null, reply.TextBody, reply.HtmlBody),
        reply.HtmlBody,
        reply.GetAttachments().Select(file => new ClientReplyAttachmentResponse(file.FileName, file.ContentType, file.Size)).ToArray());

    // The replies end with the exchange they belong to: the next offer, an acceptance or a rejection.
    private async Task ClearRepliesAsync(InspectionRequest request, CancellationToken cancellationToken)
    {
        if (clientReplies is not null) await clientReplies.RemoveForRequestAsync(request.Id, cancellationToken);
        request.MarkClientReplyRead();
    }

    private static QuoteResponse Map(
        Quote quote, bool canManage, IReadOnlyList<OutboundEmailSummary> emails, QuoteClientDetails? clientDetails, InspectionRequest request,
        IReadOnlyList<ClientReplyResponse>? replies = null)
    {
        var items = quote.GetItems();
        return new QuoteResponse(
            quote.Id,
            quote.RequestId,
            quote.Version,
            quote.AmountPiastres,
            quote.ValidUntil,
            quote.Status,
            quote.ClientReply,
            quote.CreatedAt,
            quote.ProposalNumber,
            quote.ClientName,
            quote.ValidForDays,
            quote.Message,
            items.Select(item => new QuoteItemResponse(
                item.RequestItemId,
                item.Description ?? item.Type,
                item.Type,
                item.PrNumber,
                item.Quantity,
                item.UnitPricePiastres,
                item.PricingUnit,
                item.TotalPiastres)).ToArray(),
            quote.GetScopeOfWork(),
            quote.GetNotes(),
            quote.GetUnpricedItems().Where(item => item.RequestItemId is not null).Select(item => item.RequestItemId!.Value).ToArray(),
            items.Where(item => item.IsMachine).Sum(item => item.Quantity),
            canManage && quote.IsEditable,
            quote.IsExpired,
            quote.SentAt,
            quote.UpdatedAt,
            quote.SupersededAt,
            emails.Where(email => email.QuoteId == quote.Id)
                .OrderBy(email => email.CreatedAt)
                .Select(email => new QuoteEmailResponse(
                    email.Kind, email.Status, email.ToAddress, email.Attempts, email.SentAt, email.LastError,
                    email.Cc?.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [], email.Subject))
                .ToArray(),
            quote.ContactName,
            quote.QuotationNumber,
            replies ?? [],
            quote.SubtotalPiastres,
            quote.DiscountPercent,
            quote.DiscountPiastres,
            quote.VatPercent,
            quote.VatPiastres,
            quote.TotalWithVatPiastres,
            quote.Subject,
            quote.HeaderTitle,
            QuotationPdfModelFactory.SuggestedSubject(quote),
            clientDetails,
            Table: PricingTableMapper.ToResponse(quote),
            SuggestedScope: canManage ? PricingTableMapper.SuggestedScope(quote) : [],
            MachinesToAdd: canManage ? PricingTableMapper.MachinesToAdd(quote, request) : [],
            Currency: quote.Currency);
    }
}
