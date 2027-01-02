using System.Globalization;
using System.Text;
using Inspecta.Application.Exceptions;
using Inspecta.Application.Interfaces;
using Inspecta.Application.Pdf;
using Inspecta.Application.Pdf.Models;
using Inspecta.Domain.Entities;
using Inspecta.Domain.Enums;

namespace Inspecta.Application.Services;

public sealed class QuoteDeliveryService(
    IRequestRepository requestRepository,
    ICoordinatorEmailConfigRepository configRepository,
    IUserRepository userRepository,
    IOutboundEmailRepository outboundEmailRepository,
    ISecretProtector secretProtector,
    IPdfGenerator pdfGenerator,
    IEmailSender emailSender,
    QuoteDeliveryOptions? options = null,
    IEmailBranding? branding = null,
    ICompanyBrandingProvider? companyBranding = null,
    IMailboxAuthenticator? mailboxAuthenticator = null,
    IQuotationContentProvider? quotationContent = null) : IQuoteDeliveryService
{
    /// <summary>The outgoing server and sign-in of a coordinator mailbox: the password, or a fresh Microsoft access token.</summary>
    internal static async Task<SmtpSettings> SmtpSettingsAsync(
        CoordinatorEmailConfig config,
        IMailboxAuthenticator? authenticator,
        ISecretProtector secretProtector,
        CancellationToken cancellationToken)
    {
        var smtp = config.ResolveSmtp();
        var credential = authenticator is null
            ? new MailboxCredential(config.EmailUsername, secretProtector.Unprotect(config.EncryptedPassword), null)
            : await authenticator.GetAsync(config, cancellationToken);
        return new SmtpSettings(smtp.Server, smtp.Port, smtp.UseSsl, credential.Username, credential.Password ?? string.Empty, credential.AccessToken);
    }

    public async Task<QuoteEmailPlan> PlanAsync(
        InspectionRequest request,
        Quote quote,
        OutboundEmailKind kind,
        QuoteEmailDraft? draft,
        CancellationToken cancellationToken = default,
        QuotationContentSnapshot? snapshot = null)
    {
        var source = await requestRepository.GetEmailAsync(request.Id, cancellationToken);
        var (toAddress, toName, replies) = ResolveTarget(source, draft);
        var copies = CertificateDeliveryService.NormalizeCopies(draft?.Cc, toAddress);
        var coordinator = request.CoordinatorId is Guid coordinatorId ? await userRepository.GetByIdAsync(coordinatorId, cancellationToken) : null;
        var config = request.CoordinatorId is Guid configOwner ? await configRepository.GetByCoordinatorAsync(configOwner, cancellationToken) : null;

        var subject = string.IsNullOrWhiteSpace(draft?.Subject)
            ? ComposeSubject(quote, kind, request.ClientName)
            : CertificateDeliveryService.CleanSubject(draft.Subject);
        var body = string.IsNullOrWhiteSpace(draft?.Body)
            ? ComposeBody(kind, quote, toName, coordinator?.FullName ?? string.Empty, source?.Subject)
            : draft.Body.Trim();
        if (body.Length > CertificateDeliveryService.MaxBodyLength)
            throw new ArgumentException($"The email text is longer than {CertificateDeliveryService.MaxBodyLength} characters.");
        var fromAddress = config is null || coordinator is null ? null : ResolveFromAddress(config, coordinator);
        var company = companyBranding is null ? null : await companyBranding.GetAsync(request.ManagerId, cancellationToken);
        snapshot ??= quotationContent is null ? null : await quotationContent.ForQuoteAsync(quote, request, coordinator, company, cancellationToken);
        var pdfName = pdfGenerator.Generate(QuotationPdfModelFactory.Create(quote, request, coordinator?.FullName ?? string.Empty, DateTimeOffset.UtcNow, company, snapshot)).FileName;

        // While emailing is off nothing is sent, so nothing about the address or the mailbox can stop the Send button.
        var blockers = new List<string>();
        if (options is not { Enabled: false })
        {
            if (toAddress is null) blockers.Add("There is no address to send to: the request did not come from an email. Type one in the To field.");
            if (config is null) blockers.Add("The coordinator mailbox is not configured.");
        }

        var preview = EmailLayout.ForCoordinator(
            body, coordinator, fromAddress, source, EmailLayout.BrandingFor(company, branding), EmailLayout.PreviewLogoFor(request.ManagerId, company));
        return new QuoteEmailPlan(
            options is not { Enabled: false }, toAddress, toName, copies, subject, body, pdfName, fromAddress, coordinator?.FullName, replies, blockers, preview.Html,
            draft?.Extra is { Count: > 0 } extra ? extra.Select(file => file.FileName).ToArray() : null);
    }

    // One send per quotation and kind at a time, also across two requests that both read a failed attempt before either retried it.
    // The service runs as one instance, so a lock in memory is enough.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, SemaphoreSlim> InFlight = new();

    public async Task<OutboundEmail?> DeliverAsync(
        InspectionRequest request,
        Quote quote,
        OutboundEmailKind kind,
        QuoteEmailDraft? draft = null,
        CancellationToken cancellationToken = default,
        QuotationContentSnapshot? snapshot = null)
    {
        var gate = InFlight.GetOrAdd($"{quote.Id}:{kind}", _ => new SemaphoreSlim(1, 1));
        if (!await gate.WaitAsync(0, cancellationToken))
            throw new Exceptions.AuthException("delivery_in_progress", "This email is already being sent. Wait for it to finish.", 409);
        try
        {
            return await DeliverOnceAsync(request, quote, kind, draft, snapshot, cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<OutboundEmail?> DeliverOnceAsync(
        InspectionRequest request,
        Quote quote,
        OutboundEmailKind kind,
        QuoteEmailDraft? draft,
        QuotationContentSnapshot? snapshot,
        CancellationToken cancellationToken)
    {
        // Temporarily switched off (QuoteDelivery:Enabled=false): nothing is emailed, the quotation and request still change state.
        if (options is { Enabled: false }) return null;

        var source = await requestRepository.GetEmailAsync(request.Id, cancellationToken);
        // A request that did not come from an email is only marked, unless the coordinator typed an address to send to.
        if (source is null && string.IsNullOrWhiteSpace(draft?.To)) return null;

        var existing = await outboundEmailRepository.GetAsync(quote.Id, kind, cancellationToken);
        // Already delivered (a previous call sent it but did not finish saving the quote): never send twice.
        if (existing is { Status: OutboundEmailStatus.Sent }) return existing;
        if (existing is { Status: OutboundEmailStatus.Pending, IsStalePending: false })
            throw new InvalidOperationException("This email is already being sent.");

        var (toAddress, toName, _) = ResolveTarget(source, draft);
        if (toAddress is null) throw new ArgumentException("The original email has no address to reply to.");
        if (request.CoordinatorId is not Guid coordinatorId || request.ManagerId is not Guid managerId)
            throw new InvalidOperationException("The request has no coordinator to send the email from.");

        var config = await configRepository.GetByCoordinatorAsync(coordinatorId, cancellationToken)
            ?? throw new ArgumentException(
                "The coordinator mailbox is not configured, so the quotation cannot be emailed. Configure the mailbox first.");
        var coordinator = await userRepository.GetByIdAsync(coordinatorId, cancellationToken)
            ?? throw new KeyNotFoundException("Coordinator was not found.");
        var fromAddress = ResolveFromAddress(config, coordinator);
        // Resolved before anything is recorded: a mailbox that must be connected again stops here with a clear 409
        // and leaves no half-finished email behind that would block the retry.
        var smtpSettings = await SmtpSettingsAsync(config, mailboxAuthenticator, secretProtector, cancellationToken);
        var company = companyBranding is null ? null : await companyBranding.GetAsync(request.ManagerId, cancellationToken);
        // The PDF and the preview of it are drawn from the same values: the ones the caller keeps with the quotation as it is sent, or what it was sent with.
        snapshot ??= quotationContent is null ? null : await quotationContent.ForQuoteAsync(quote, request, coordinator, company, cancellationToken);
        var plan = await PlanAsync(request, quote, kind, draft, cancellationToken, snapshot);
        var pdf = pdfGenerator.Generate(QuotationPdfModelFactory.Create(quote, request, coordinator.FullName, DateTimeOffset.UtcNow, company, snapshot));
        var row = existing;
        if (row is null)
            row = OutboundEmail.Create(managerId, request.Id, quote.Id, kind, DomainOf(fromAddress));
        row.BeginAttempt(
            toAddress,
            toName,
            fromAddress,
            coordinator.FullName,
            plan.Subject,
            plan.Body,
            source?.MessageId,
            source is null ? null : string.Join(' ', new[] { source.References, source.MessageId }.Where(value => !string.IsNullOrWhiteSpace(value))),
            pdf.FileName,
            pdf.Content,
            plan.Cc,
            snapshot?.ToJson());

        if (existing is null) await outboundEmailRepository.AddAsync(row, cancellationToken);
        else await outboundEmailRepository.SaveAsync(cancellationToken);

        var laidOut = EmailLayout.ForCoordinator(row.BodyText, coordinator, fromAddress, source, EmailLayout.BrandingFor(company, branding));
        try
        {
            await emailSender.SendAsync(
                smtpSettings,
                new OutgoingEmail(
                    row.FromAddress, row.FromName, row.ToAddress, row.ToName, row.Subject, laidOut.Text, row.MessageId,
                    row.InReplyTo, row.References, row.AttachmentFileName, row.AttachmentContent,
                    MoreAttachments: draft?.Extra is { Count: > 0 } ? draft.Extra : null,
                    Cc: row.Cc.Count == 0 ? null : row.Cc,
                    BodyHtml: laidOut.Html,
                    InlineImages: laidOut.InlineImages),
                cancellationToken);
        }
        catch (Exception exception)
        {
            row.MarkFailed(exception.Message);
            await outboundEmailRepository.SaveAsync(CancellationToken.None);
            throw exception as EmailDeliveryException ?? new EmailDeliveryException("The email could not be sent.", exception);
        }

        // Recorded straight away: if saving the quote fails afterwards, a retry finds the email already sent.
        row.MarkSent();
        await outboundEmailRepository.SaveAsync(CancellationToken.None);
        return row;
    }

    // The address typed by the coordinator wins; otherwise the sender of the original email (and the mail stays in its thread).
    private static (string? Address, string? Name, bool RepliesToOriginal) ResolveTarget(RequestEmail? source, QuoteEmailDraft? draft)
    {
        var original = source is null ? null : ResolveRecipient(source);
        if (!string.IsNullOrWhiteSpace(draft?.To))
        {
            var typed = CertificateDeliveryService.NormalizeAddress(draft.To, "To");
            var sameAsOriginal = original is not null && string.Equals(original.Address, typed, StringComparison.OrdinalIgnoreCase);
            return (typed, sameAsOriginal ? original!.Name : null, source is not null);
        }

        return original is null ? (null, null, false) : (original.Address, original.Name, true);
    }

    // The sender asked to be answered at Reply-To when they set one on the same domain as From; otherwise the From address. A Reply-To on
    // another domain is never used by itself: anyone can forge a known client's From and set a Reply-To of their own, and the offer, the
    // certificates and the invoice would go to them. The coordinator can still type that address in the To field.
    public static EmailAddressInfo? ResolveRecipient(RequestEmail source)
    {
        var replyTo = source.GetReplyToAddresses().FirstOrDefault(address => !string.IsNullOrWhiteSpace(address.Address));
        if (replyTo is not null &&
            (string.IsNullOrWhiteSpace(source.FromAddress) ||
             string.Equals(DomainOf(replyTo.Address), DomainOf(source.FromAddress), StringComparison.OrdinalIgnoreCase)))
            return replyTo;
        return string.IsNullOrWhiteSpace(source.FromAddress) ? null : new EmailAddressInfo(source.FromAddress, source.FromName);
    }

    internal static string ResolveFromAddress(CoordinatorEmailConfig config, AppUser coordinator) =>
        config.EmailUsername.Contains('@', StringComparison.Ordinal) ? config.EmailUsername : coordinator.Email;

    internal static string DomainOf(string address)
    {
        var at = address.LastIndexOf('@');
        return at >= 0 && at < address.Length - 1 ? address[(at + 1)..] : "inspecta.local";
    }

    // Says what is being sent: the offer, a revised offer (a counter offer) or the confirmation of the order.
    private static string ComposeSubject(Quote quote, OutboundEmailKind kind, string? clientName)
    {
        var subject = kind == OutboundEmailKind.Accept
            ? $"Order Confirmation - Quotation {quote.ProposalNumber}"
            : quote.Version > 1 ? $"Revised Quotation {quote.ProposalNumber}" : $"Quotation {quote.ProposalNumber}";
        var client = string.IsNullOrWhiteSpace(clientName) ? quote.ClientName : clientName;
        return string.IsNullOrWhiteSpace(client) ? subject : $"{subject} - {client.Trim()}";
    }

    private static string ComposeBody(
        OutboundEmailKind kind,
        Quote quote,
        string? recipientName,
        string coordinatorName,
        string? originalSubject)
    {
        var body = new StringBuilder();
        body.AppendLine("Dears,");
        body.AppendLine("good day,");
        body.AppendLine();
        var regarding = string.IsNullOrWhiteSpace(originalSubject) ? string.Empty : $" regarding \"{originalSubject.Trim()}\"";
        body.AppendLine(kind == OutboundEmailKind.Accept
            ? $"We are pleased to confirm that we accept your request{regarding}. Please find attached our quotation {quote.ProposalNumber} for:"
            : $"Thank you for your enquiry{regarding}. Please find attached our technical and commercial offer {quote.ProposalNumber} for:");
        body.AppendLine();
        foreach (var item in quote.GetItems())
        {
            // A written row prints the quantity as it was typed, and nothing when it was left empty; its description may have more than one line.
            var name = item.Description ?? item.Type;
            if (item.Cells is null) body.AppendLine($"- {name} x {item.Quantity.ToString(CultureInfo.InvariantCulture)}");
            else body.AppendLine($"- {name.ReplaceLineEndings(" ")}" + (item.Cells.Quantity is { } quantity ? $" x {quantity}" : string.Empty));
        }

        body.AppendLine();
        string Money(long piastres) => $"{(piastres / 100m).ToString("N2", CultureInfo.InvariantCulture)} {quote.Currency}";
        var percent = (decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);
        if (quote.DiscountPercent > 0m)
        {
            body.AppendLine($"Total: {Money(quote.SubtotalPiastres)}");
            body.AppendLine($"Discount ({percent(quote.DiscountPercent)}%): - {Money(quote.DiscountPiastres)}");
            body.AppendLine($"Total after discount: {Money(quote.AmountPiastres)}");
        }
        else
        {
            body.AppendLine($"Total: {Money(quote.AmountPiastres)}");
        }

        if (quote.VatPercent > 0m)
        {
            body.AppendLine($"VAT ({percent(quote.VatPercent)}%): {Money(quote.VatPiastres)}");
            body.AppendLine($"Total including VAT: {Money(quote.TotalWithVatPiastres)}");
        }
        body.AppendLine($"Valid for {quote.ValidForDays.ToString(CultureInfo.InvariantCulture)} days from the date of this email.");
        if (!string.IsNullOrWhiteSpace(quote.Message))
        {
            body.AppendLine();
            body.AppendLine(quote.Message);
        }

        body.AppendLine();
        body.AppendLine("Regards,");
        return body.ToString();
    }
}

/// <summary>Turns the emailing of quotations on or off (<c>QuoteDelivery:Enabled</c>). On unless configured otherwise.</summary>
public sealed record QuoteDeliveryOptions(bool Enabled = true);
