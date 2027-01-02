using System.Security.Claims;
using Inspecta.Application.Contracts.Clients;
using Inspecta.Application.Contracts.Quotations;
using Inspecta.Application.Contracts.Requests;
using Inspecta.Application.Interfaces;
using Inspecta.Application.Services;
using Inspecta.Domain.Entities;
using Inspecta.Domain.Enums;
using Inspecta.Infrastructure.Data;
using Inspecta.Infrastructure.Repositories;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Inspecta.Domain.Tests;

/// <summary>Opening a man day with its draft against a real database: both are saved, or neither.</summary>
public sealed class ManDayDraftPersistenceTests : IDisposable
{
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private readonly DbContextOptions<InspectaDbContext> options;
    private readonly AppUser manager = AppUser.Create("manager@example.com", "Manager", UserRole.TechnicalManager);
    private readonly AppUser coordinator;
    private readonly AppUser inspector;
    private readonly Guid clientId;

    public ManDayDraftPersistenceTests()
    {
        connection.Open();
        options = new DbContextOptionsBuilder<InspectaDbContext>().UseSqlite(connection).Options;
        coordinator = AppUser.Create("coordinator@example.com", "Coordinator", UserRole.Coordinator, managerId: manager.Id);
        inspector = AppUser.Create("inspector@example.com", "Inspector", UserRole.Inspector, managerId: manager.Id);
        using var db = Context();
        db.Database.EnsureCreated();
        db.Users.AddRange(manager, coordinator, inspector);
        db.SaveChanges();
        clientId = new ClientService(new EfClientRepository(db), new EfUserRepository(db)).CreateAsync(new CreateClientRequest
        {
            Name = "Al Noor", Location = "Cairo", CertificatesEmail = "certificates@alnoor.com",
            Contacts = [new CreateClientContactRequest { Name = "Mona", Email = "mona@alnoor.com", IsPrimary = true }]
        }, manager.Id).Result.Id;
    }

    public void Dispose() => connection.Dispose();

    private InspectaDbContext Context() => new(options, new CurrentTenant(new HttpContextAccessor
    {
        HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("role", "admin")], "test")) }
    }));

    private async Task<RequestResponse> Create(bool? prepareQuotation, Func<IQuoteRepository, IQuoteRepository>? around = null)
    {
        await using var db = Context();
        IQuoteRepository quotes = new EfQuoteRepository(db);
        var service = new InspectionRequestService(
            new EfRequestRepository(db), new EfUserRepository(db), clientRepository: new EfClientRepository(db),
            quoteRepository: around?.Invoke(quotes) ?? quotes, transactions: new EfTransactionRunner(db));
        return await service.CreateManDayAsync(
            new CreateManDayRequest { ClientId = clientId, InspectorId = inspector.Id, ScheduledAt = DateTimeOffset.UtcNow.AddDays(1), PrepareQuotation = prepareQuotation },
            coordinator.Id, "coordinator", manager.Id);
    }

    private List<Quote> Quotes(Guid requestId)
    {
        using var db = Context();
        return db.Quotes.AsNoTracking().Where(quote => quote.RequestId == requestId).OrderBy(quote => quote.Version).ToList();
    }

    private static QuoteService Service(InspectaDbContext db) => new(
        new EfQuoteRepository(db), new EfRequestRepository(db), null!, null!, new EfOutboundEmailRepository(db), new EfUserRepository(db));

    [Fact]
    public async Task AManDayFromTheNewScreenOpensADraftWithItsRow()
    {
        var manDay = await Create(prepareQuotation: true);

        Assert.Equal((JobStatus.Assigned, RequestKind.ManDay), (manDay.Status, manDay.Kind));
        var quotes = Quotes(manDay.Id);
        Assert.Equal([0, 1], quotes.Select(quote => quote.Version));
        Assert.True(quotes[0].IsPlaceholder);

        await using var db = Context();
        var draft = await Service(db).GetAsync(manDay.Id, quotes[1].Id, coordinator.Id, "coordinator");
        Assert.True(draft.CanEdit);
        Assert.Equal(new PricingRowResponse(null, "Man day (inspector)", "Per Day", "1", null, null, null, null, 0), Assert.Single(draft.Table!.Rows));
        Assert.Empty(draft.SuggestedScope!);
        Assert.Equal(Inspecta.Application.Pdf.QuotationDefaults.NotesFor(null), draft.Notes);
        Assert.Empty(draft.ProposalNumber);
    }

    [Theory, InlineData(null), InlineData(false)]
    public async Task AManDayFromTheEarlierScreenIsAsBefore(bool? prepareQuotation)
    {
        var manDay = await Create(prepareQuotation);

        var only = Assert.Single(Quotes(manDay.Id));
        Assert.True(only.IsPlaceholder);
        Assert.Equal(1, only.Version);
    }

    [Fact]
    public async Task AnEarlierManDaysPlaceholderStepsAsideInTheSameSave()
    {
        var manDay = await Create(prepareQuotation: null);

        await using (var db = Context())
            await Service(db).CreateAsync(manDay.Id, coordinator.Id, "coordinator", new CreateQuoteRequest());

        var quotes = Quotes(manDay.Id);
        Assert.Equal([(0, true), (1, false)], quotes.Select(quote => (quote.Version, quote.IsPlaceholder)));
    }

    [Fact]
    public async Task ARequestGivenToAnInspectorIsNotOverwrittenByASendThatStartedBefore()
    {
        var request = InspectionRequest.Create("Al Noor", "Cairo", clientId, [RequestItem.Create("Crane", 1)], coordinator.Id, managerId: manager.Id, manDayDays: 1);
        request.TransitionTo(JobStatus.QuoteDraft, coordinator.Id);
        await using (var db = Context()) { db.Requests.Add(request); await db.SaveChangesAsync(); }

        await using var sending = Context();
        await using var assigning = Context();
        var loadedBefore = await sending.Requests.SingleAsync(value => value.Id == request.Id);
        (await assigning.Requests.SingleAsync(value => value.Id == request.Id)).AssignBeforeQuotation(inspector.Id, DateTimeOffset.UtcNow.AddDays(1), coordinator.Id);
        await assigning.SaveChangesAsync();
        loadedBefore.TransitionTo(JobStatus.QuoteSent, coordinator.Id);

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => sending.SaveChangesAsync());
        await using var check = Context();
        Assert.Equal(JobStatus.Assigned, (await check.Requests.SingleAsync(value => value.Id == request.Id)).Status);
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task AQuotationCannotBeAcceptedAndReplacedAtOnce(bool acceptedFirst)
    {
        var manDay = await Create(prepareQuotation: false);
        var quote = Quote.Create(manDay.Id, 2, 5_000, DateTimeOffset.UtcNow.AddDays(10), coordinator.Id, requestNumber: "INT/9/2027 rev01");
        quote.SetDraftDetails([QuoteItem.Row(null, null, null, "Man day", "Day", "1", 5_000, null, null, null)], null, "Al Noor");
        quote.Send();
        await using (var db = Context()) { db.Quotes.Add(quote); await db.SaveChangesAsync(); }

        await using var accepting = Context();
        await using var replacing = Context();
        (await accepting.Quotes.SingleAsync(value => value.Id == quote.Id)).RecordClientDecision(QuoteStatus.Accepted);
        (await replacing.Quotes.SingleAsync(value => value.Id == quote.Id)).Supersede();
        var (first, second) = acceptedFirst ? (accepting, replacing) : (replacing, accepting);

        await first.SaveChangesAsync();
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
    }

    [Fact]
    public async Task TwoPeopleWorkingOnTheSameJobDoNotStopEachOther()
    {
        var manDay = await Create(prepareQuotation: false);
        await using var first = Context();
        await using var second = Context();
        var one = await first.Requests.SingleAsync(value => value.Id == manDay.Id);
        var two = await second.Requests.SingleAsync(value => value.Id == manDay.Id);
        one.TransitionTo(JobStatus.TaskAccepted, inspector.Id);
        await first.SaveChangesAsync();
        two.UseReviewer(manager.Id);

        await second.SaveChangesAsync();
    }

    [Fact]
    public async Task AFailedSaveLeavesNeitherTheJobNorItsDraft()
    {
        await Assert.ThrowsAsync<IOException>(() => Create(prepareQuotation: true, quotes => new FailsOnTheSecond(quotes)));

        await using var db = Context();
        Assert.Empty(db.Requests);
        Assert.Empty(db.Quotes);
    }

    private sealed class FailsOnTheSecond(IQuoteRepository real) : IQuoteRepository
    {
        private int added;

        public Task AddAsync(Quote quote, CancellationToken cancellationToken = default) =>
            ++added == 2 ? throw new IOException("The connection was lost.") : real.AddAsync(quote, cancellationToken);

        public Task<Quote?> GetByIdAsync(Guid quoteId, CancellationToken cancellationToken = default) => real.GetByIdAsync(quoteId, cancellationToken);
        public Task<IReadOnlyList<Quote>> ListForRequestAsync(Guid requestId, CancellationToken cancellationToken = default) => real.ListForRequestAsync(requestId, cancellationToken);
        public Task<IReadOnlyList<Quote>> ListAsync(QuoteListFilter filter, CancellationToken cancellationToken = default) => real.ListAsync(filter, cancellationToken);
        public Task SaveAsync(CancellationToken cancellationToken = default) => real.SaveAsync(cancellationToken);
    }
}
