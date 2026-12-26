using System.Text.Json;
using Inspecta.Application.Authorization;
using Inspecta.Application.Contracts.Company;
using Inspecta.Application.Contracts.Quotations;
using Inspecta.Application.Contracts.Requests;
using Inspecta.Application.Interfaces;
using Inspecta.Application.Pdf;
using Inspecta.Application.Pdf.Models;
using Inspecta.Application.Services;
using Inspecta.Domain.Entities;
using Inspecta.Infrastructure.Pdf.Templates;

namespace Inspecta.Domain.Tests;

/// <summary>
/// Step 2 and 3 of the company quotation content: a company edits the terms, bank accounts and contacts of its quotations, a coordinator sets the
/// job title and phone of their signature, and a quotation that was sent keeps printing what it was sent with.
/// </summary>
public sealed class QuotationContentTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly Guid CompanyId = QuotationTests.ManagerId;

    private static CompanyBranding NourBranding() => new(
        "Nour Inspection", "Nour Inspection", "Nour Inspection", "", "12 Nile St", ["+20 1"], ["info@nour.example"], "nour.example", "", null, null, "#112233", "#445566");

    private sealed class FakeContentRepository : ICompanyQuotationContentRepository
    {
        public Dictionary<Guid, CompanyQuotationContent> Rows { get; } = [];

        public Task<CompanyQuotationContent?> GetAsync(Guid companyId, bool tracking, CancellationToken cancellationToken = default) =>
            Task.FromResult(Rows.GetValueOrDefault(companyId));

        public Task AddAsync(CompanyQuotationContent content, CancellationToken cancellationToken = default)
        {
            Rows[content.CompanyId] = content;
            return Task.CompletedTask;
        }

        public Task SaveAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class FakeBranding(CompanyBranding? branding) : ICompanyBrandingProvider
    {
        public CompanyBranding? Value { get; set; } = branding;

        public Task<CompanyBranding?> GetAsync(Guid? managerId, CancellationToken cancellationToken = default) => Task.FromResult(Value);
    }

    private sealed class FakeCompanies(params Guid[] ids) : ICompanyRepository
    {
        public Task<Company?> GetByIdAsync(Guid id, bool tracking = false, CancellationToken cancellationToken = default) =>
            Task.FromResult(ids.Contains(id) ? Company.Create("Test company", id: id) : null);

        public Task<IReadOnlyDictionary<Guid, Company>> GetByIdsAsync(IReadOnlyCollection<Guid> ids2, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, Company>>(new Dictionary<Guid, Company>());

        public Task<IReadOnlyList<Company>> ListAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<Company>>([]);
        public Task AddAsync(Company company, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task SaveAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class FakeClients : IClientRepository
    {
        public List<Client> Items { get; } = [];

        public Task<Client?> GetByIdAsync(Guid clientId, bool tracking, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.SingleOrDefault(client => client.Id == clientId));

        public Task<IReadOnlyList<Client>> ListAsync(bool includeArchived, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<Client>>(Items);

        public Task<IReadOnlyList<InspectionRequest>> GetRequestHistoryAsync(Guid clientId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<InspectionRequest>>([]);

        public Task<(int Requests, int Items, int Reminders)> CountDependenciesAsync(Guid clientId, CancellationToken cancellationToken = default) => Task.FromResult((0, 0, 0));
        public Task AddAsync(Client value, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RemoveAsync(Client value, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task SaveAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class Setup
    {
        public FakeContentRepository Repository { get; } = new();
        public FakeBranding Branding { get; }
        public QuotationContentService Content { get; }
        public QuotationTests.Fixture Fixture { get; }

        /// <summary>The clients on record; the request belongs to none of them until a test says so.</summary>
        public FakeClients Clients { get; } = new();

        public Setup(CompanyBranding? branding = null)
        {
            var users = new IncomingEmailRequestTests.FakeUserRepository([QuotationTests.Coordinator]);
            Branding = new FakeBranding(branding);
            Content = new QuotationContentService(Repository, Branding, users, clients: Clients);
            Fixture = QuotationTests.Fixture.WithContent(Content, companyBranding: Branding);
        }

        public Task<QuotationContentResponse> Save(string term, string account = "123") => Content.SaveAsync(
            CompanyId,
            new SaveQuotationContentRequest
            {
                Terms = [new QuotationContentTerm(term, ["Payment within {days} days."]), new QuotationContentTerm("Bank", [], ShowBankAccounts: true)],
                BankAccounts = [new QuotationContentBankAccount("Integrity International", "CIB", "EGP", account)],
                Contacts = new QuotationContentContacts(["Addr " + term], ["+20 100"], ["offer@" + term.ToLowerInvariant() + ".example"], "site.example")
            },
            QuotationTests.CoordinatorId);

        /// <summary>A draft with both machines priced.</summary>
        public async Task<QuoteResponse> PricedDraft()
        {
            var request = Fixture.Request;
            var quote = await Fixture.Service.CreateAsync(request.Id, QuotationTests.CoordinatorId, "coordinator", new CreateQuoteRequest());
            return await Fixture.Service.UpdateAsync(request.Id, quote.Id, QuotationTests.CoordinatorId, "coordinator", new UpdateQuoteRequest
            {
                ProposalNumber = "INT/417/2026 rev01",
                Items =
                [
                    new UpdateQuoteItem { RequestItemId = Fixture.Crane.Id, UnitPricePiastres = 1_200_000 },
                    new UpdateQuoteItem { RequestItemId = Fixture.Receiver.Id, UnitPricePiastres = 850_000 }
                ]
            });
        }

        public async Task<QuotationPdfModel> PdfModel(Guid quoteId)
        {
            await Fixture.Service.GetPdfAsync(Fixture.Request.Id, quoteId, QuotationTests.CoordinatorId, "coordinator");
            return Fixture.Pdf.LastModel!;
        }

        /// <summary>A client on record with one contact, the primary one.</summary>
        public Client ClientWith(string name, string phone, string email, string address)
        {
            var client = Client.Create(name, address: address, managerId: CompanyId);
            client.ReplaceContacts([ClientContact.Create(client.Id, "Al Noor", email, phone, true)]);
            Clients.Items.Add(client);
            return client;
        }

        public async Task<Quote> Entity(Guid quoteId) => (await Fixture.Quotes.GetByIdAsync(quoteId))!;
    }

    private static string Of(object? value) => JsonSerializer.Serialize(value, Json);

    // ---- What a company prints ---------------------------------------------------------------------------------------

    [Fact]
    public async Task ACompanyThatSavesTermsAndBankAccountsGetsTheTermsPage()
    {
        var setup = new Setup(NourBranding());
        var draft = await setup.PricedDraft();
        Assert.Empty((await setup.PdfModel(draft.Id)).Content!.Terms);

        await setup.Save("Nour");
        var model = await setup.PdfModel(draft.Id);

        Assert.Equal(["Nour", "Bank"], model.Content!.Terms.Select(term => term.Title));
        Assert.Equal("123", Assert.Single(model.Content.BankAccounts).AccountNumber);
        var company = QuotationEffectiveCompany.Of(model, DefaultCompanyProfile.Instance);
        Assert.Equal(2, company.Terms.Count);
        Assert.Equal("Addr Nour", company.Address);
    }

    [Fact]
    public async Task ACompanyWithoutSavedContentHasNoTermsAndIntegrityHasItsBuiltInContent()
    {
        var other = new Setup(NourBranding());
        var otherModel = await other.PdfModel((await other.PricedDraft()).Id);
        Assert.Empty(otherModel.Content!.Terms);
        Assert.Empty(otherModel.Content.BankAccounts);
        // The contacts it prints are its profile's, copied in so a sent quotation does not follow later profile edits.
        Assert.Equal(["12 Nile St"], otherModel.Content.Contacts.Addresses);
        Assert.Equal(["+20 1"], otherModel.Content.Contacts.Phones);
        Assert.Equal(["coordinator@example.com", "info@nour.example"], otherModel.Content.Contacts.Emails); // on the earlier layout the coordinator who prepared it comes first
        Assert.Equal("nour.example", otherModel.Content.Contacts.Website);
        Assert.Null(otherModel.Content.Signatories); // no signatories: the coordinator signs

        var builtIn = new Setup();
        var builtInModel = await builtIn.PdfModel((await builtIn.PricedDraft()).Id);
        // The built-in layout never lists the coordinator's email.
        Assert.Equal(Of(BuiltInQuotationContent.Instance), Of(builtInModel.Content));
        Assert.Equal(["rewan.khattab@integrity-intl.com", "nada.ali@integrity-intl.com"], builtInModel.Content!.Contacts.Emails);
    }

    [Fact]
    public async Task TheBuiltInLayoutNeverPrintsTheCoordinatorsEmailOrNameInTheSignatureAndIsSignedByTheTwoSignatories()
    {
        var setup = new Setup();
        var draft = await setup.PricedDraft();
        await setup.Content.SaveAsync(CompanyId, new SaveQuotationContentRequest
        {
            Contacts = new QuotationContentContacts(["Addr"], ["+20 100"], ["info@integrity.example"], "site.example")
        }, QuotationTests.CoordinatorId);

        var model = await setup.PdfModel(draft.Id);

        Assert.Equal(["info@integrity.example"], model.Content!.Contacts.Emails);
        Assert.Equal(["Ahmed Khalil", "Mohamed Bassuny"], model.Content.Signatories!.Select(signatory => signatory.Name));
        Assert.Equal("Technical Manager", model.Content.Signatories![0].Title);
    }

    [Fact]
    public async Task SavedSignatoriesReplaceTheDefaultAnOmittedListKeepsThemAndAnEmptyListRemovesThem()
    {
        var setup = new Setup();
        var draft = await setup.PricedDraft();

        // Never set: the default ones.
        var before = await setup.Content.GetAsync(CompanyId);
        Assert.Equal(["Ahmed Khalil", "Mohamed Bassuny"], before.Signatories!.Select(signatory => signatory.Name));

        var saved = await setup.Content.SaveAsync(CompanyId, new SaveQuotationContentRequest
        {
            Signatories = [new QuotationContentSignatory("  Sara Ali ", "CEO", "+20 111", "sara@x.example")]
        }, QuotationTests.CoordinatorId);
        var only = Assert.Single(saved.Signatories!);
        Assert.Equal(("Sara Ali", "CEO", "+20 111", "sara@x.example"), (only.Name, only.Title, only.Phone, only.Email));
        var model = await setup.PdfModel(draft.Id);
        Assert.Equal("Sara Ali", Assert.Single(model.Content!.Signatories!).Name);

        // A save that leaves the field out (an older screen) keeps what is saved.
        var kept = await setup.Content.SaveAsync(CompanyId, new SaveQuotationContentRequest { Terms = [] }, QuotationTests.CoordinatorId);
        Assert.Equal("Sara Ali", Assert.Single(kept.Signatories!).Name);

        // An empty list is the company's choice to have none: the coordinator signs.
        var none = await setup.Content.SaveAsync(CompanyId, new SaveQuotationContentRequest { Signatories = [] }, QuotationTests.CoordinatorId);
        Assert.Empty(none.Signatories!);
        Assert.Empty((await setup.PdfModel(draft.Id)).Content!.Signatories!);
    }

    [Fact]
    public async Task SignatoriesAreCheckedBeforeAnythingIsSaved()
    {
        var setup = new Setup();
        var tooMany = new[] { "A", "B", "C" }.Select(name => new QuotationContentSignatory(name)).ToArray();

        await Assert.ThrowsAsync<ArgumentException>(() => setup.Content.SaveAsync(CompanyId, new SaveQuotationContentRequest { Signatories = tooMany }, QuotationTests.CoordinatorId));
        await Assert.ThrowsAsync<ArgumentException>(() => setup.Content.SaveAsync(CompanyId, new SaveQuotationContentRequest { Signatories = [new QuotationContentSignatory(" ")] }, QuotationTests.CoordinatorId));
        await Assert.ThrowsAsync<ArgumentException>(() => setup.Content.SaveAsync(CompanyId, new SaveQuotationContentRequest { Signatories = [new QuotationContentSignatory("A", Email: "not-an-email")] }, QuotationTests.CoordinatorId));
        Assert.True((await setup.Content.GetAsync(CompanyId)).IsDefault);
    }

    [Fact]
    public async Task ASentQuotationKeepsItsSignatoriesWhenTheCompanyChangesThem()
    {
        var setup = new Setup();
        await setup.Content.SaveAsync(CompanyId, new SaveQuotationContentRequest
        {
            Signatories = [new QuotationContentSignatory("First Signer", "Boss")]
        }, QuotationTests.CoordinatorId);
        var draft = await setup.PricedDraft();
        await setup.Fixture.Service.SendAsync(setup.Fixture.Request.Id, draft.Id, QuotationTests.CoordinatorId, "coordinator");

        await setup.Content.SaveAsync(CompanyId, new SaveQuotationContentRequest { Signatories = [new QuotationContentSignatory("Second Signer")] }, QuotationTests.CoordinatorId);

        var model = await setup.PdfModel(draft.Id);
        Assert.Equal("First Signer", Assert.Single(model.Content!.Signatories!).Name);
    }

    // ---- What the coordinator types: the subject and the header title ----------------------------------------------------

    [Fact]
    public async Task TheCoordinatorTypesTheSubjectAndTheHeaderTitleSeparatelyAndAnEmptyBoxBringsBackTheAutomaticSubject()
    {
        var setup = new Setup();
        var draft = await setup.PricedDraft();
        var automatic = draft.SuggestedSubject;
        Assert.False(string.IsNullOrWhiteSpace(automatic));
        Assert.Null(draft.Subject);
        Assert.Equal(automatic, (await setup.PdfModel(draft.Id)).Subject);

        var typed = await Update(setup, draft, new UpdateQuoteRequest { Items = Items(setup), Subject = "Periodic inspection of the lifting equipment", HeaderTitle = "Lifting equipment" });
        Assert.Equal("Periodic inspection of the lifting equipment", typed.Subject);
        Assert.Equal("Lifting equipment", typed.HeaderTitle);
        var model = await setup.PdfModel(draft.Id);
        Assert.Equal("Periodic inspection of the lifting equipment", model.Subject);
        Assert.Equal("Lifting equipment", model.HeaderTitle);

        // Left out: both stay. Empty: it is cleared and the automatic subject is printed again.
        var kept = await Update(setup, draft, new UpdateQuoteRequest { Items = Items(setup) });
        Assert.Equal("Lifting equipment", kept.HeaderTitle);
        var cleared = await Update(setup, draft, new UpdateQuoteRequest { Items = Items(setup), Subject = "  ", HeaderTitle = "" });
        Assert.Null(cleared.Subject);
        Assert.Null(cleared.HeaderTitle);
        model = await setup.PdfModel(draft.Id);
        Assert.Equal(automatic, model.Subject);
        Assert.Null(model.HeaderTitle);
    }

    [Fact]
    public async Task TheCoordinatorChangesTheClientsDetailsForThisQuotationAndAnEmptyBoxBringsBackTheClientsOwn()
    {
        var setup = new Setup();
        var draft = await setup.PricedDraft();
        var own = draft.ClientDetails!;
        Assert.False(string.IsNullOrWhiteSpace(own.Address));

        var typed = await Update(setup, draft, new UpdateQuoteRequest { Items = Items(setup), ClientPhone = "+20 100\n+20 111", ClientAddress = "Zone B3" });
        Assert.Equal(new QuoteClientDetails("+20 100\n+20 111", own.Email, "Zone B3"), typed.ClientDetails);
        Assert.Equal(new QuotationClientDetails("+20 100\n+20 111", own.Email, "Zone B3"), (await setup.PdfModel(draft.Id)).Client);
        Assert.Equal(typed.ClientDetails, (await setup.Fixture.Service.ListAsync(setup.Fixture.Request.Id, QuotationTests.CoordinatorId, "coordinator")).Single().ClientDetails);

        // Left out: they stay. Empty: the client's own again.
        Assert.Equal(typed.ClientDetails, (await Update(setup, draft, new UpdateQuoteRequest { Items = Items(setup) })).ClientDetails);
        var cleared = await Update(setup, draft, new UpdateQuoteRequest { Items = Items(setup), ClientPhone = "", ClientAddress = " " });
        Assert.Equal(own, cleared.ClientDetails);
    }

    [Fact]
    public async Task BoxesSentBackAsTheyWereShownStillFollowTheClient()
    {
        var setup = new Setup();
        var draft = await setup.PricedDraft();
        var own = draft.ClientDetails!;
        Assert.False(string.IsNullOrWhiteSpace(own.Email));

        // The screen sends every box on each save. The offer is now addressed to somebody else, so the first person's email does not stay behind.
        var saved = await Update(setup, draft, new UpdateQuoteRequest
        {
            Items = Items(setup), ContactName = "Somebody Else", ClientPhone = own.Phone ?? "", ClientEmail = own.Email, ClientAddress = own.Address
        });

        Assert.Equal(own with { Email = null }, saved.ClientDetails);
        var entity = await setup.Entity(draft.Id);
        Assert.Equal((null, null, null), (entity.ClientPhone, entity.ClientEmail, entity.ClientAddress));
    }

    [Fact]
    public async Task ADraftFollowsTheClientsRecordAndASentQuotationKeepsWhatItWasSentWith()
    {
        var setup = new Setup();
        var client = setup.ClientWith("Delta Steel", "+20 100", "old@delta.example", "Zone B3");
        setup.Fixture.Request.SetClient(client.Id);
        var draft = await setup.PricedDraft();
        Assert.Equal(new QuoteClientDetails("+20 100", "old@delta.example", "Zone B3"), draft.ClientDetails);

        // Only the phone is typed; the email still follows the record, and the record itself is not touched.
        await Update(setup, draft, new UpdateQuoteRequest { Items = Items(setup), ClientPhone = "+20 999" });
        Assert.Equal("+20 100", client.Contacts.Single().Phone);
        client.ReplaceContacts([ClientContact.Create(client.Id, "Al Noor", "new@delta.example", "+20 111", true)]);
        var expected = new QuotationClientDetails("+20 999", "new@delta.example", "Zone B3");
        Assert.Equal(expected, (await setup.PdfModel(draft.Id)).Client);

        await setup.Fixture.Service.SendAsync(setup.Fixture.Request.Id, draft.Id, QuotationTests.CoordinatorId, "coordinator");
        client.ReplaceContacts([]);

        Assert.Equal(expected, (await setup.PdfModel(draft.Id)).Client);
        var sent = await setup.Fixture.Service.GetAsync(setup.Fixture.Request.Id, draft.Id, QuotationTests.CoordinatorId, "coordinator");
        Assert.Equal(new QuoteClientDetails("+20 999", "new@delta.example", "Zone B3"), sent.ClientDetails);
    }

    [Fact]
    public async Task WhatWasTypedForOneClientIsNotPrintedForAnother()
    {
        var setup = new Setup();
        var request = setup.Fixture.Request;
        request.SetClient(setup.ClientWith("Delta Steel", "+20 100", "a@delta.example", "Zone B3").Id);
        var right = setup.ClientWith("Nile Cement", "+20 200", "b@nile.example", "Helwan");
        var draft = await setup.PricedDraft();
        await Update(setup, draft, new UpdateQuoteRequest { Items = Items(setup), ClientPhone = "+20 999", ClientAddress = "Gate 4" });

        var saved = await setup.Fixture.Service.SaveRequestAndPrepareQuotationAsync(
            request.Id, QuotationTests.CoordinatorId, "coordinator", new UpdateRequestDetailsRequest { ClientId = right.Id, ClientName = right.Name, Location = "Helwan", PrepareQuotation = true });

        Assert.Equal(new QuoteClientDetails("+20 200", "b@nile.example", "Helwan"), saved.Quotation!.ClientDetails);
    }

    [Fact]
    public async Task ASentQuotationKeepsTheClientsDetailsItWasSentWith()
    {
        var setup = new Setup();
        var draft = await setup.PricedDraft();
        await Update(setup, draft, new UpdateQuoteRequest { Items = Items(setup), ClientPhone = "+20 100", ClientEmail = "reem@delta.example", ClientAddress = "Zone B3" });

        var sent = await setup.Fixture.Service.SendAsync(setup.Fixture.Request.Id, draft.Id, QuotationTests.CoordinatorId, "coordinator");

        var expected = new QuotationClientDetails("+20 100", "reem@delta.example", "Zone B3");
        Assert.Equal(expected, setup.Fixture.Pdf.LastModel!.Client); // the emailed PDF
        Assert.Equal(expected, QuotationContentSnapshot.FromJson((await setup.Entity(draft.Id)).CompanyContentJson)!.Client);
        Assert.Equal(expected, (await setup.PdfModel(draft.Id)).Client);
        Assert.Equal(new QuoteClientDetails("+20 100", "reem@delta.example", "Zone B3"), sent.ClientDetails);
    }

    private static UpdateQuoteItem[] Items(Setup setup) =>
    [
        new UpdateQuoteItem { RequestItemId = setup.Fixture.Crane.Id, UnitPricePiastres = 1_200_000 },
        new UpdateQuoteItem { RequestItemId = setup.Fixture.Receiver.Id, UnitPricePiastres = 850_000 }
    ];

    private static Task<QuoteResponse> Update(Setup setup, QuoteResponse draft, UpdateQuoteRequest request) =>
        setup.Fixture.Service.UpdateAsync(setup.Fixture.Request.Id, draft.Id, QuotationTests.CoordinatorId, "coordinator", request);

    [Fact]
    public async Task IntegritysSavedContentReplacesTheBuiltInContent()
    {
        var setup = new Setup();
        var draft = await setup.PricedDraft();

        await setup.Save("Integrity");
        var model = await setup.PdfModel(draft.Id);

        Assert.Equal(["Integrity", "Bank"], model.Content!.Terms.Select(term => term.Title));
        var company = QuotationEffectiveCompany.Of(model, DefaultCompanyProfile.Instance);
        Assert.Equal(["Addr Integrity"], company.Addresses);
        Assert.Equal(["offer@integrity.example"], company.Emails); // the built-in layout never lists the coordinator's email
        Assert.Equal("site.example", company.Website);
        Assert.DoesNotContain(company.Terms, term => term.Title == "Offer Validity");
    }

    [Fact]
    public async Task TheContentOfAnUnsavedCompanyIsTheDefaultAndOfASavedOneIsMarkedAsSaved()
    {
        var setup = new Setup();

        var before = await setup.Content.GetAsync(CompanyId);
        Assert.True(before.IsDefault);
        Assert.Equal(Of(BuiltInQuotationContent.Instance.Terms.Select(term => new QuotationContentTerm(term.Title, term.Points, term.ShowBankAccounts))), Of(before.Terms));
        Assert.Null(before.UpdatedAt);

        var after = await setup.Save("Saved");
        Assert.False(after.IsDefault);
        Assert.Equal(["Saved", "Bank"], after.Terms.Select(term => term.Title));
        Assert.False((await setup.Content.GetAsync(CompanyId)).IsDefault);

        var other = new Setup(NourBranding());
        var nothing = await other.Content.GetAsync(CompanyId);
        Assert.True(nothing.IsDefault);
        Assert.Empty(nothing.Terms);
        Assert.Empty(nothing.BankAccounts);
    }

    [Fact]
    public async Task SavingRecordsWhoChangedTheContentAndWhen()
    {
        var setup = new Setup();
        var before = DateTimeOffset.UtcNow.AddSeconds(-1);

        var saved = await setup.Save("Mine");

        Assert.InRange(saved.UpdatedAt!.Value, before, DateTimeOffset.UtcNow.AddSeconds(1));
        Assert.Equal(QuotationTests.CoordinatorId, saved.UpdatedBy!.Id);
        Assert.Equal("Eng. Ahmed", saved.UpdatedBy.FullName);
        Assert.Equal(QuotationTests.CoordinatorId, setup.Repository.Rows[CompanyId].UpdatedById);

        var later = await setup.Save("Again");
        Assert.True(later.UpdatedAt >= saved.UpdatedAt);
        Assert.Single(setup.Repository.Rows);
    }

    [Fact]
    public async Task AnUnknownCompanyIsNotFoundAndSavesNothing()
    {
        var content = new QuotationContentService(
            new FakeContentRepository(), new FakeBranding(null), new IncomingEmailRequestTests.FakeUserRepository(), new FakeCompanies(CompanyId));

        await Assert.ThrowsAsync<KeyNotFoundException>(() => content.GetAsync(Guid.NewGuid()));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => content.SaveAsync(Guid.NewGuid(), new SaveQuotationContentRequest(), CompanyId));
        Assert.True((await content.GetAsync(CompanyId)).IsDefault);
    }

    // ---- The limits ---------------------------------------------------------------------------------------------------

    private static QuotationContentTerm Term(string title = "Payment", int points = 1, bool bank = false, int pointLength = 10) =>
        new(title, Enumerable.Range(0, points).Select(_ => new string('p', pointLength)).ToArray(), bank);

    private static QuotationContentBankAccount Account(
        string? beneficiary = "Nour", string? bank = "NBE", string? currency = "EGP", string? number = "123", string? iban = null, string? swift = null) =>
        new(beneficiary, bank, currency, number, iban, swift);

    public static TheoryData<string, SaveQuotationContentRequest> Breaking => new()
    {
        { "13 sections", new SaveQuotationContentRequest { Terms = Enumerable.Range(0, 13).Select(index => Term("S" + index)).ToArray() } },
        { "title too long", new SaveQuotationContentRequest { Terms = [Term(new string('t', 121))] } },
        { "empty title", new SaveQuotationContentRequest { Terms = [Term("  ")] } },
        { "16 points", new SaveQuotationContentRequest { Terms = [Term(points: 16)] } },
        { "point too long", new SaveQuotationContentRequest { Terms = [Term(pointLength: 601)] } },
        { "two bank sections", new SaveQuotationContentRequest { Terms = [Term("A", bank: true), Term("B", bank: true)] } },
        { "6 accounts", new SaveQuotationContentRequest { BankAccounts = Enumerable.Range(0, 6).Select(_ => Account()).ToArray() } },
        { "no beneficiary", new SaveQuotationContentRequest { BankAccounts = [Account(beneficiary: " ")] } },
        { "no bank", new SaveQuotationContentRequest { BankAccounts = [Account(bank: null)] } },
        { "bank name too long", new SaveQuotationContentRequest { BankAccounts = [Account(bank: new string('b', 201))] } },
        { "currency too long", new SaveQuotationContentRequest { BankAccounts = [Account(currency: "EGPEGPEGPEGP")] } },
        { "no number and no iban", new SaveQuotationContentRequest { BankAccounts = [Account(number: null)] } },
        { "number too long", new SaveQuotationContentRequest { BankAccounts = [Account(number: new string('1', 41))] } },
        { "iban too long", new SaveQuotationContentRequest { BankAccounts = [Account(number: null, iban: new string('A', 35))] } },
        { "iban with symbols", new SaveQuotationContentRequest { BankAccounts = [Account(iban: "EG64-0010")] } },
        { "short swift", new SaveQuotationContentRequest { BankAccounts = [Account(swift: "CIBE")] } },
        { "swift of 9", new SaveQuotationContentRequest { BankAccounts = [Account(swift: "CIBEEGCX0")] } },
        { "4 addresses", new SaveQuotationContentRequest { Contacts = new QuotationContentContacts(Addresses: ["a", "b", "c", "d"]) } },
        { "address too long", new SaveQuotationContentRequest { Contacts = new QuotationContentContacts(Addresses: [new string('a', 121)]) } },
        { "4 phones", new SaveQuotationContentRequest { Contacts = new QuotationContentContacts(Phones: ["1", "2", "3", "4"]) } },
        { "phone too long", new SaveQuotationContentRequest { Contacts = new QuotationContentContacts(Phones: [new string('1', 31)]) } },
        { "4 emails", new SaveQuotationContentRequest { Contacts = new QuotationContentContacts(Emails: ["a@x", "b@x", "c@x", "d@x"]) } },
        { "email too long", new SaveQuotationContentRequest { Contacts = new QuotationContentContacts(Emails: [new string('e', 96) + "@x.co"]) } },
        { "email without @", new SaveQuotationContentRequest { Contacts = new QuotationContentContacts(Emails: ["nobody.example"]) } },
        { "website too long", new SaveQuotationContentRequest { Contacts = new QuotationContentContacts(Website: new string('w', 101)) } }
    };

    [Theory]
    [MemberData(nameof(Breaking))]
    public async Task QuotationContentRejectsWhatBreaksTheLimits(string what, SaveQuotationContentRequest request)
    {
        var setup = new Setup();
        await setup.Save("Kept");

        var failure = await Assert.ThrowsAsync<ArgumentException>(() => setup.Content.SaveAsync(CompanyId, request, QuotationTests.CoordinatorId));

        Assert.False(string.IsNullOrWhiteSpace(failure.Message), what);
        // Nothing was changed: the content that was saved before is still there.
        Assert.Equal("Kept", (await setup.Content.GetAsync(CompanyId)).Terms[0].Title);
    }

    [Fact]
    public async Task TheLimitsThemselvesAreAccepted()
    {
        var setup = new Setup();

        var saved = await setup.Content.SaveAsync(CompanyId, new SaveQuotationContentRequest
        {
            Terms = Enumerable.Range(0, 12).Select(index => Term(new string('t', 120), points: 15, bank: index == 0, pointLength: 600)).Select((term, index) => term with { ShowBankAccounts = index == 0 }).ToArray(),
            BankAccounts = Enumerable.Range(0, 5).Select(index => Account(number: new string('1', 40), iban: "EG64 0010 0089 0000 0100 0728 5319 3".Replace(" ", string.Empty)[..29], swift: index % 2 == 0 ? "CIBEEGCX" : "CIBEEGCX089")).ToArray(),
            Contacts = new QuotationContentContacts([new string('a', 120), "b", "c"], [new string('1', 30), "2", "3"], [new string('e', 95) + "@x.co", "b@x.example", "c@x.example"], new string('w', 100))
        }, QuotationTests.CoordinatorId);

        Assert.Equal(12, saved.Terms.Count);
        Assert.Equal(5, saved.BankAccounts.Count);
        Assert.Equal(3, saved.Contacts.Emails!.Count);
    }

    [Fact]
    public async Task TextIsTrimmedAndStrippedOfControlCharactersAndBlankEntriesAreDropped()
    {
        var setup = new Setup();

        var saved = await setup.Content.SaveAsync(CompanyId, new SaveQuotationContentRequest
        {
            Terms = [new QuotationContentTerm("  Pay\u0007ment ", ["  one\n ", "   ", "two"])],
            Contacts = new QuotationContentContacts(Phones: ["  +20 1 ", " ", "+20 1"])
        }, QuotationTests.CoordinatorId);

        Assert.Equal("Payment", saved.Terms[0].Title);
        Assert.Equal(["one", "two"], saved.Terms[0].Points);
        Assert.Equal(["+20 1"], saved.Contacts.Phones);
    }

    // ---- A sent quotation keeps what it was sent with ---------------------------------------------------------------

    [Fact]
    public async Task ASentQuotationKeepsTheContentItWasSentWith()
    {
        var setup = new Setup();
        QuotationTests.Coordinator.SetSignatureDetails("Senior Coordinator", "+20 100 111 2222");
        try
        {
            await setup.Save("First");
            var draft = await setup.PricedDraft();
            await setup.Fixture.Service.SendAsync(setup.Fixture.Request.Id, draft.Id, QuotationTests.CoordinatorId, "coordinator");

            // The email that went out was drawn from the same values that are now kept with the quotation.
            var emailed = setup.Fixture.Pdf.LastModel!;
            Assert.Single(setup.Fixture.Sender.Sent);
            Assert.Equal(["First", "Bank"], emailed.Content!.Terms.Select(term => term.Title));
            Assert.Equal("Senior Coordinator", emailed.PreparedByTitle);
            Assert.Equal("+20 100 111 2222", emailed.PreparedByPhone);
            Assert.Equal("coordinator@example.com", emailed.PreparedByEmail);

            // The company changes its terms and the coordinator her title and phone afterwards.
            await setup.Save("Second", account: "999");
            QuotationTests.Coordinator.SetSignatureDetails("Manager", "+20 999");

            var model = await setup.PdfModel(draft.Id);
            Assert.Equal(["First", "Bank"], model.Content!.Terms.Select(term => term.Title));
            Assert.Equal("123", model.Content.BankAccounts[0].AccountNumber);
            Assert.Equal(["Addr First"], model.Content.Contacts.Addresses);
            Assert.Equal("Senior Coordinator", model.PreparedByTitle);
            Assert.Equal("+20 100 111 2222", model.PreparedByPhone);
            Assert.Equal(Of(emailed.Content), Of(model.Content));
            Assert.NotNull((await setup.Entity(draft.Id)).CompanyContentJson);
        }
        finally
        {
            QuotationTests.Coordinator.SetSignatureDetails("", "");
        }
    }

    [Fact]
    public async Task AQuotationSentBeforeThisChangePrintsAsBefore()
    {
        var setup = new Setup();
        var draft = await setup.PricedDraft();
        // Sent the way it was before snapshots existed: nothing was kept with it.
        (await setup.Entity(draft.Id)).Send();
        await setup.Save("Edited");
        QuotationTests.Coordinator.SetSignatureDetails("Manager", "+20 999");
        try
        {
            var model = await setup.PdfModel(draft.Id);

            Assert.Null(model.Content);
            Assert.Equal("Coordinator", model.PreparedByTitle);
            Assert.Null(model.PreparedByPhone);
            Assert.Null(model.PreparedByEmail);
            // Without content the proposal prints the built-in terms, bank accounts and contacts, as it always did.
            var company = QuotationEffectiveCompany.Of(model, DefaultCompanyProfile.Instance);
            Assert.Equal(Of(BuiltInQuotationContent.Instance.Terms), Of(company.Terms));
            // The company's emails were added to the footer later, and the cover printed no client details.
            Assert.Empty(company.Emails);
            var sent = await setup.Fixture.Service.GetAsync(setup.Fixture.Request.Id, draft.Id, QuotationTests.CoordinatorId, "coordinator");
            Assert.Equal(new QuoteClientDetails(null, null, null), sent.ClientDetails);
        }
        finally
        {
            QuotationTests.Coordinator.SetSignatureDetails("", "");
        }
    }

    [Fact]
    public async Task AnotherCompanysQuotationSentBeforeThisChangeStillHasNoTermsPage()
    {
        var setup = new Setup(NourBranding());
        var draft = await setup.PricedDraft();
        (await setup.Entity(draft.Id)).Send();
        await setup.Save("Edited");

        var model = await setup.PdfModel(draft.Id);

        Assert.Null(model.Content);
        Assert.Empty(QuotationEffectiveCompany.Of(model, DefaultCompanyProfile.Instance).Terms);
    }

    [Fact]
    public async Task ADraftAlwaysShowsTheLiveContent()
    {
        var setup = new Setup();
        var draft = await setup.PricedDraft();

        await setup.Save("One");
        Assert.Equal("One", (await setup.PdfModel(draft.Id)).Content!.Terms[0].Title);

        await setup.Save("Two");
        QuotationTests.Coordinator.SetSignatureDetails("Lead", null);
        try
        {
            var model = await setup.PdfModel(draft.Id);
            Assert.Equal("Two", model.Content!.Terms[0].Title);
            Assert.Equal("Lead", model.PreparedByTitle);
        }
        finally
        {
            QuotationTests.Coordinator.SetSignatureDetails("", "");
        }

        Assert.Null((await setup.Entity(draft.Id)).CompanyContentJson);
    }

    [Fact]
    public async Task AFailedSendStoresNoSnapshotAndTheRetryTakesTheCurrentContent()
    {
        var setup = new Setup();
        await setup.Save("Before");
        var draft = await setup.PricedDraft();
        setup.Fixture.Sender.Failure = new Application.Exceptions.EmailDeliveryException("The mail server said no.");

        await Assert.ThrowsAsync<Application.Exceptions.EmailDeliveryException>(() =>
            setup.Fixture.Service.SendAsync(setup.Fixture.Request.Id, draft.Id, QuotationTests.CoordinatorId, "coordinator"));
        var entity = await setup.Entity(draft.Id);
        Assert.False(entity.IsSent);
        Assert.Null(entity.CompanyContentJson);

        await setup.Save("After");
        setup.Fixture.Sender.Failure = null;
        await setup.Fixture.Service.SendAsync(setup.Fixture.Request.Id, draft.Id, QuotationTests.CoordinatorId, "coordinator");

        var snapshot = QuotationContentSnapshot.FromJson((await setup.Entity(draft.Id)).CompanyContentJson);
        Assert.Equal("After", snapshot!.Content.Terms[0].Title);
        Assert.Equal("After", setup.Fixture.Pdf.LastModel!.Content!.Terms[0].Title);
    }

    [Fact]
    public async Task AcceptingAnUnsentQuotationStoresTheSnapshot()
    {
        var setup = new Setup();
        await setup.Save("Accepted");
        var draft = await setup.PricedDraft();

        await setup.Fixture.Service.AcceptAsync(setup.Fixture.Request.Id, draft.Id, QuotationTests.CoordinatorId, "coordinator");

        var snapshot = QuotationContentSnapshot.FromJson((await setup.Entity(draft.Id)).CompanyContentJson);
        Assert.Equal("Accepted", snapshot!.Content.Terms[0].Title);
        Assert.Equal("Coordinator", snapshot.PreparedByTitle);
        Assert.Equal("Accepted", setup.Fixture.Pdf.LastModel!.Content!.Terms[0].Title);

        // Later edits do not reach it.
        await setup.Save("Later");
        Assert.Equal("Accepted", (await setup.PdfModel(draft.Id)).Content!.Terms[0].Title);
    }

    [Fact]
    public async Task AcceptingAQuotationThatWasAlreadySentDoesNotReplaceItsSnapshot()
    {
        var setup = new Setup();
        await setup.Save("Sent");
        var draft = await setup.PricedDraft();
        await setup.Fixture.Service.SendAsync(setup.Fixture.Request.Id, draft.Id, QuotationTests.CoordinatorId, "coordinator");
        var kept = (await setup.Entity(draft.Id)).CompanyContentJson;

        await setup.Save("Edited");
        await setup.Fixture.Service.AcceptAsync(setup.Fixture.Request.Id, draft.Id, QuotationTests.CoordinatorId, "coordinator");

        Assert.Equal(kept, (await setup.Entity(draft.Id)).CompanyContentJson);
        Assert.Equal("Sent", setup.Fixture.Pdf.LastModel!.Content!.Terms[0].Title);
    }

    [Fact]
    public async Task ARetryAfterALostSaveStoresWhatWasReallyEmailedNotAFreshCapture()
    {
        var setup = new Setup();
        await setup.Save("Emailed");
        var draft = await setup.PricedDraft();
        var request = setup.Fixture.Request;
        var quote = await setup.Entity(draft.Id);

        // The first send reached the client with the content as it was, but the quotation was never marked as sent (the save was lost).
        var emailedFrom = await setup.Content.CaptureAsync(quote, request, QuotationTests.Coordinator, null);
        await setup.Fixture.Delivery.DeliverAsync(request, quote, Domain.Enums.OutboundEmailKind.Offer, null, default, emailedFrom);
        Assert.Single(setup.Fixture.Sender.Sent);
        Assert.False(quote.IsSent);

        // The company edits its content, and the coordinator presses Send again: the email is not sent twice.
        await setup.Save("Edited");
        await setup.Fixture.Service.SendAsync(request.Id, draft.Id, QuotationTests.CoordinatorId, "coordinator");

        Assert.Single(setup.Fixture.Sender.Sent);
        var kept = QuotationContentSnapshot.FromJson((await setup.Entity(draft.Id)).CompanyContentJson);
        Assert.Equal("Emailed", kept!.Content.Terms[0].Title);
        Assert.Equal(Of(emailedFrom.Content), Of(kept.Content));
        Assert.Equal("Emailed", (await setup.PdfModel(draft.Id)).Content!.Terms[0].Title);
    }

    [Fact]
    public async Task ASentQuotationOfACompanyWithoutSavedContactsIsFullyFrozenAndKeepsItsProfileContacts()
    {
        var setup = new Setup(NourBranding());
        var draft = await setup.PricedDraft();
        await setup.Fixture.Service.SendAsync(setup.Fixture.Request.Id, draft.Id, QuotationTests.CoordinatorId, "coordinator");

        // The company then changes the contacts of its profile.
        setup.Branding.Value = NourBranding() with { Address = "99 New St", Phones = ["+20 999"], Emails = ["new@nour.example"], Website = "new.example" };

        var model = await setup.PdfModel(draft.Id);
        var company = QuotationEffectiveCompany.Of(model, DefaultCompanyProfile.Instance);
        Assert.Equal("12 Nile St", company.Address);
        Assert.Equal(["+20 1"], company.Phones);
        Assert.Equal("coordinator@example.com | info@nour.example", company.Email);
        Assert.Equal("nour.example", company.Website);

        // A draft of the same company follows the profile as before.
        var second = new Setup(NourBranding());
        var other = await second.PricedDraft();
        second.Branding.Value = NourBranding() with { Address = "99 New St" };
        Assert.Equal("99 New St", QuotationEffectiveCompany.Of(await second.PdfModel(other.Id), DefaultCompanyProfile.Instance).Address);
    }

    [Fact]
    public async Task SavedContactsWinOverTheProfileAndOnlyTheEmptyOnesAreFilledFromIt()
    {
        var setup = new Setup(NourBranding());
        await setup.Content.SaveAsync(CompanyId, new SaveQuotationContentRequest
        {
            Terms = [new QuotationContentTerm("T", ["p"])],
            Contacts = new QuotationContentContacts(Phones: ["+20 555"])
        }, QuotationTests.CoordinatorId);

        var model = await setup.PdfModel((await setup.PricedDraft()).Id);

        Assert.Equal(["+20 555"], model.Content!.Contacts.Phones);
        Assert.Equal(["12 Nile St"], model.Content.Contacts.Addresses);
        Assert.Equal(["coordinator@example.com", "info@nour.example"], model.Content.Contacts.Emails);
    }

    // ---- The signature (step 3) ----------------------------------------------------------------------------------------

    [Fact]
    public void TheSignatureShowsTheCoordinatorsJobTitlePhoneAndEmail()
    {
        var model = QuotationCompanyContentTests.Model();

        Assert.Equal(["Coordinator"], QuotationPdfTemplate.SignatureLines(model with { PreparedByTitle = "" }));
        Assert.Equal(["Coordinator"], QuotationPdfTemplate.SignatureLines(model with { PreparedByTitle = "  " }));
        Assert.Equal(["Senior Coordinator", "+20 100", "a@example.com"],
            QuotationPdfTemplate.SignatureLines(model with { PreparedByTitle = "Senior Coordinator", PreparedByPhone = "+20 100", PreparedByEmail = "a@example.com" }));
        Assert.Equal(["Coordinator", "a@example.com"],
            QuotationPdfTemplate.SignatureLines(model with { PreparedByTitle = "Coordinator", PreparedByPhone = " ", PreparedByEmail = "a@example.com" }));
    }

    [Fact]
    public async Task TheSnapshotOfADraftUsesTheTitleOrCoordinatorAndOnlyThePhoneThereIs()
    {
        var setup = new Setup();
        var draft = await setup.PricedDraft();

        var plain = await setup.PdfModel(draft.Id);
        Assert.Equal("Coordinator", plain.PreparedByTitle);
        Assert.Null(plain.PreparedByPhone);
        Assert.Equal("coordinator@example.com", plain.PreparedByEmail);

        QuotationTests.Coordinator.SetSignatureDetails("Senior Coordinator", "+20 100");
        try
        {
            var set = await setup.PdfModel(draft.Id);
            Assert.Equal("Senior Coordinator", set.PreparedByTitle);
            Assert.Equal("+20 100", set.PreparedByPhone);
        }
        finally
        {
            QuotationTests.Coordinator.SetSignatureDetails("", "");
        }
    }

    [Fact]
    public void AUserSetsAJobTitleAndPhoneWithinTheLimitsAndEmptyClearsThem()
    {
        var user = AppUser.Create("someone@example.com", "Someone", Domain.Enums.UserRole.Coordinator, phone: "+20 1");

        user.SetSignatureDetails("  Senior\u0007 Coordinator ", " +20 100 ");
        Assert.Equal("Senior Coordinator", user.JobTitle);
        Assert.Equal("+20 100", user.Phone);

        Assert.Throws<ArgumentException>(() => user.SetSignatureDetails(new string('t', 101), null));
        Assert.Throws<ArgumentException>(() => user.SetSignatureDetails(null, new string('1', 41)));
        Assert.Equal("Senior Coordinator", user.JobTitle);

        // A missing value leaves that field as it is; only an empty one clears it.
        user.SetSignatureDetails("Lead", null);
        Assert.Equal("Lead", user.JobTitle);
        Assert.Equal("+20 100", user.Phone);
        user.SetSignatureDetails(null, "+20 200");
        Assert.Equal("Lead", user.JobTitle);
        Assert.Equal("+20 200", user.Phone);

        user.SetSignatureDetails("", null);
        Assert.Null(user.JobTitle);
        Assert.Equal("+20 200", user.Phone);
        user.SetSignatureDetails(null, " ");
        Assert.Null(user.Phone);
    }

    [Fact]
    public void AUserWhosePhoneWasSetLongerThanTheLimitCanStillSaveOnlyTheJobTitle()
    {
        var longPhone = new string('1', 55);
        var user = AppUser.Create("long@example.com", "Long", Domain.Enums.UserRole.Coordinator, phone: longPhone);

        user.SetSignatureDetails("Senior Coordinator", null);
        Assert.Equal("Senior Coordinator", user.JobTitle);
        Assert.Equal(longPhone, user.Phone);

        // Sending the same phone back (a form pre-filled from the account) changes nothing and is not refused.
        user.SetSignatureDetails("Lead", " " + longPhone + " ");
        Assert.Equal("Lead", user.JobTitle);
        Assert.Equal(longPhone, user.Phone);

        // A different phone is checked against the limit.
        Assert.Throws<ArgumentException>(() => user.SetSignatureDetails("Other", new string('2', 41)));
        Assert.Equal("Lead", user.JobTitle);
        Assert.Equal(longPhone, user.Phone);
    }

    // ---- Who may edit -----------------------------------------------------------------------------------------------------

    [Fact]
    public void OnlyTechnicalManagersCompanyAdminsAndThePlatformOwnerMayEditQuotationContent()
    {
        Assert.Equal(
            new[] { RoleNames.Admin, RoleNames.CompanyAdmin, RoleNames.TechnicalManager }.Order(),
            RolePermissions.RolesWith(Permissions.CompanyEditQuotationContent).Order());
        foreach (var role in new[] { RoleNames.Coordinator, RoleNames.Inspector, RoleNames.FinancialManager, RoleNames.GeneralManager })
            Assert.False(RolePermissions.Has(role, Permissions.CompanyEditQuotationContent), role);
    }
}
