using Inspecta.Application.Contracts.Company;
using Inspecta.Application.Interfaces;
using Inspecta.Application.Pdf;
using Inspecta.Application.Pdf.Models;
using Inspecta.Domain.Entities;

namespace Inspecta.Application.Services;

/// <summary>
/// What a company says about its quotations (terms, bank accounts, contacts) and what a quotation prints from it and from its coordinator.
/// No saved row means the company never saved any: the built-in company then prints its built-in content (nothing is written to the
/// database for it), every other company prints none.
/// </summary>
public sealed class QuotationContentService(
    ICompanyQuotationContentRepository repository,
    ICompanyBrandingProvider brandingProvider,
    IUserRepository userRepository,
    ICompanyRepository? companies = null,
    IClientRepository? clients = null) : IQuotationContentService, IQuotationContentProvider
{
    public async Task<QuotationContentResponse> GetAsync(Guid companyId, CancellationToken cancellationToken = default)
    {
        await EnsureCompanyAsync(companyId, cancellationToken);
        var row = await repository.GetAsync(companyId, tracking: false, cancellationToken);
        var branding = await brandingProvider.GetAsync(companyId, cancellationToken);
        if (row is not null) return await MapAsync(row, DefaultSignatories(branding), cancellationToken);

        var content = QuotationEffectiveCompany.UsesBuiltInLayout(branding) ? BuiltInQuotationContent.Instance : QuotationCompanyContent.Empty;
        return new QuotationContentResponse(
            content.Terms.Select(term => new QuotationContentTerm(term.Title, term.Points, term.ShowBankAccounts)).ToArray(),
            content.BankAccounts.Select(account => new QuotationContentBankAccount(
                account.Beneficiary, account.Bank, account.Currency, account.AccountNumber, account.Iban, account.Swift)).ToArray(),
            new QuotationContentContacts(content.Contacts.Addresses, content.Contacts.Phones, content.Contacts.Emails, content.Contacts.Website),
            IsDefault: true,
            UpdatedAt: null,
            UpdatedBy: null,
            Signatories: ToContract(content.Signatories));
    }

    // What the company prints when it never set signatories: the built-in company its built-in ones, every other company none.
    private static IReadOnlyList<QuotationSignatory>? DefaultSignatories(CompanyBranding? branding) =>
        QuotationEffectiveCompany.UsesBuiltInLayout(branding) ? BuiltInQuotationContent.Instance.Signatories : null;

    private static IReadOnlyList<QuotationContentSignatory> ToContract(IReadOnlyList<QuotationSignatory>? signatories) =>
        (signatories ?? []).Select(signatory => new QuotationContentSignatory(signatory.Name, signatory.Title, signatory.Phone, signatory.Email)).ToArray();

    public async Task<QuotationContentResponse> SaveAsync(
        Guid companyId, SaveQuotationContentRequest request, Guid actorId, CancellationToken cancellationToken = default)
    {
        await EnsureCompanyAsync(companyId, cancellationToken);
        var row = await repository.GetAsync(companyId, tracking: true, cancellationToken);
        var isNew = row is null;
        row ??= CompanyQuotationContent.Create(companyId);

        // The domain checks every limit before it changes anything, so a bad request saves nothing.
        row.Replace(request.Terms, request.BankAccounts, request.Contacts, actorId, signatories: request.Signatories);

        if (isNew) await repository.AddAsync(row, cancellationToken);
        else await repository.SaveAsync(cancellationToken);
        return await MapAsync(row, DefaultSignatories(await brandingProvider.GetAsync(companyId, cancellationToken)), cancellationToken);
    }

    public async Task<QuotationContentSnapshot?> ForQuoteAsync(
        Quote quote, InspectionRequest request, AppUser? coordinator, CompanyBranding? branding, CancellationToken cancellationToken = default)
    {
        // Sent: exactly what it was sent with (null for one sent before this was kept: it prints as it always did). A draft prints what is true now.
        if (quote.IsSent)
        {
            var kept = QuotationContentSnapshot.FromJson(quote.CompanyContentJson);
            // One sent before the client's details were kept with it prints them as they are now (it never printed them before).
            return kept is { Client: null } ? kept with { Client = await ClientDetailsAsync(quote, request, cancellationToken) } : kept;
        }

        return await CaptureAsync(quote, request, coordinator, branding, cancellationToken);
    }

    public async Task<QuotationContentSnapshot> CaptureAsync(
        Quote quote, InspectionRequest request, AppUser? coordinator, CompanyBranding? branding, CancellationToken cancellationToken = default)
    {
        var live = ResolveContacts(await LiveContentAsync(request.ManagerId, branding, cancellationToken), branding);
        // The built-in layout never lists the coordinator's email: its cover shows the client's details and its footer the company's.
        // A company on the earlier layout keeps listing it.
        var content = QuotationEffectiveCompany.UsesBuiltInLayout(branding) ? live : WithCoordinatorEmail(live, coordinator);
        return new QuotationContentSnapshot(
            content,
            coordinator?.FullName ?? string.Empty,
            string.IsNullOrWhiteSpace(coordinator?.JobTitle) ? QuotationDefaults.PreparedByTitle : coordinator.JobTitle,
            string.IsNullOrWhiteSpace(coordinator?.Phone) ? null : coordinator.Phone,
            // The coordinator's sign-in email, which is always there, not the mailbox they send from.
            string.IsNullOrWhiteSpace(coordinator?.Email) ? null : coordinator.Email,
            await ClientDetailsAsync(quote, request, cancellationToken));
    }

    public async Task<QuotationClientDetails> ClientDetailsAsync(Quote quote, InspectionRequest request, CancellationToken cancellationToken = default)
    {
        if (quote.IsSent)
        {
            // Sent before anything was kept with it: its cover prints no client details.
            var kept = QuotationContentSnapshot.FromJson(quote.CompanyContentJson);
            if (kept is null) return new QuotationClientDetails(null, null, null);
            if (kept.Client is { } sentWith) return sentWith;
        }

        var client = clients is null || request.ClientId is not Guid clientId ? null : await clients.GetByIdAsync(clientId, tracking: false, cancellationToken);
        var own = ResolveClientDetails(client, quote.ContactName, request.EmailFrom, request.EmailFromName, request.Location);
        return new QuotationClientDetails(quote.ClientPhone ?? own.Phone, quote.ClientEmail ?? own.Email, quote.ClientAddress ?? own.Address);
    }

    /// <summary>
    /// The client's phone, email and address for the cover. The person is the contact of the client with the name the offer is addressed to
    /// (the primary contact when it is addressed to nobody in particular). When the client has no such contact but the request came by email
    /// from a person with that name, their email address is used. The address is the client's address, else its location, else the request's.
    /// </summary>
    public static QuotationClientDetails ResolveClientDetails(
        Client? client, string? contactName, string? requestEmail, string? requestEmailName, string? requestLocation)
    {
        static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        var name = Clean(contactName);
        var contacts = client?.Contacts ?? [];
        var contact = name is null
            ? contacts.FirstOrDefault(item => item.IsPrimary) ?? (contacts.Count == 1 ? contacts[0] : null)
            : contacts.FirstOrDefault(item => string.Equals(item.Name?.Trim(), name, StringComparison.OrdinalIgnoreCase));
        var senderIsContact = name is null || string.Equals(Clean(requestEmailName), name, StringComparison.OrdinalIgnoreCase);
        return new QuotationClientDetails(
            Clean(contact?.Phone),
            Clean(contact?.Email) ?? (senderIsContact ? Clean(requestEmail) : null),
            Clean(client?.Address) ?? Clean(client?.Location) ?? Clean(requestLocation));
    }

    // The client answers the person who prepared the quotation: their email comes first, then the company's own contact emails (an info@
    // address, say), each once. Without a coordinator the company's emails are printed as they are.
    private static QuotationCompanyContent WithCoordinatorEmail(QuotationCompanyContent content, AppUser? coordinator)
    {
        var email = coordinator?.Email?.Trim();
        if (string.IsNullOrWhiteSpace(email)) return content;
        var emails = new[] { email }
            .Concat(content.Contacts.Emails.Where(other => !string.Equals(other?.Trim(), email, StringComparison.OrdinalIgnoreCase)))
            .ToArray();
        return content with { Contacts = content.Contacts with { Emails = emails } };
    }

    // A company on the earlier layout prints its profile contacts for any contact it left empty. They are copied into what is kept with a sent
    // quotation, so it does not follow a later change of the profile. (The earlier layout printed only the first email, so only that is copied.)
    private static QuotationCompanyContent ResolveContacts(QuotationCompanyContent content, CompanyBranding? branding)
    {
        if (branding is null || QuotationEffectiveCompany.UsesBuiltInLayout(branding)) return content;
        var contacts = content.Contacts;
        var email = branding.Emails.FirstOrDefault();
        return content with
        {
            Contacts = new QuotationContacts(
                contacts.Addresses.Count > 0 ? contacts.Addresses : string.IsNullOrWhiteSpace(branding.Address) ? [] : [branding.Address],
                contacts.Phones.Count > 0 ? contacts.Phones : branding.Phones,
                contacts.Emails.Count > 0 ? contacts.Emails : string.IsNullOrWhiteSpace(email) ? [] : [email],
                string.IsNullOrWhiteSpace(contacts.Website) ? branding.Website : contacts.Website)
        };
    }

    private async Task<QuotationCompanyContent> LiveContentAsync(Guid? companyId, CompanyBranding? branding, CancellationToken cancellationToken)
    {
        var row = companyId is Guid id ? await repository.GetAsync(id, tracking: false, cancellationToken) : null;
        if (row is not null)
        {
            var contacts = row.Contacts;
            return new QuotationCompanyContent(
                row.Terms.Select(term => new QuotationTermsSection(term.Title ?? string.Empty, term.Points ?? [], term.ShowBankAccounts)).ToArray(),
                row.BankAccounts.Select(account => new QuotationBankAccount(
                    account.Beneficiary ?? string.Empty, account.Bank ?? string.Empty, account.Currency ?? string.Empty,
                    account.AccountNumber ?? string.Empty, account.Iban ?? string.Empty, account.Swift ?? string.Empty)).ToArray(),
                new QuotationContacts(contacts.Addresses ?? [], contacts.Phones ?? [], contacts.Emails ?? [], contacts.Website ?? string.Empty),
                // Never set: the built-in company prints its built-in signatories; set (even to none): exactly that.
                row.Signatories is { } saved
                    ? saved.Select(signatory => new QuotationSignatory(
                        signatory.Name ?? string.Empty, signatory.Title ?? string.Empty, signatory.Phone, signatory.Email)).ToArray()
                    : DefaultSignatories(branding));
        }

        return QuotationEffectiveCompany.UsesBuiltInLayout(branding) ? BuiltInQuotationContent.Instance : QuotationCompanyContent.Empty;
    }

    private async Task EnsureCompanyAsync(Guid companyId, CancellationToken cancellationToken)
    {
        if (companies is not null && await companies.GetByIdAsync(companyId, tracking: false, cancellationToken) is null)
            throw new KeyNotFoundException("Company was not found.");
    }

    private async Task<QuotationContentResponse> MapAsync(
        CompanyQuotationContent row, IReadOnlyList<QuotationSignatory>? defaultSignatories, CancellationToken cancellationToken)
    {
        QuotationContentAuthor? author = null;
        if (row.UpdatedById is Guid by)
        {
            var names = await userRepository.GetFullNamesAsync([by], cancellationToken);
            if (names.TryGetValue(by, out var name)) author = new QuotationContentAuthor(by, name);
        }

        var contacts = row.Contacts;
        return new QuotationContentResponse(
            row.Terms.Select(term => new QuotationContentTerm(term.Title, term.Points ?? [], term.ShowBankAccounts)).ToArray(),
            row.BankAccounts,
            new QuotationContentContacts(contacts.Addresses ?? [], contacts.Phones ?? [], contacts.Emails ?? [], contacts.Website ?? string.Empty),
            IsDefault: false,
            row.UpdatedAt,
            author,
            row.Signatories ?? ToContract(defaultSignatories));
    }
}
