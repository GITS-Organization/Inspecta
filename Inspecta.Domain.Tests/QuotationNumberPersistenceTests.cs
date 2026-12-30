using System.Security.Claims;
using Inspecta.Application.Contracts.Quotations;
using Inspecta.Application.Exceptions;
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

/// <summary>
/// Quotation numbers against a real database: two people saving one number at the same moment, and the data step that registers the numbers
/// used before this existed.
/// </summary>
public sealed class QuotationNumberPersistenceTests : IDisposable
{
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private readonly DbContextOptions<InspectaDbContext> options;
    private readonly AppUser manager = AppUser.Create("manager@example.com", "Manager", UserRole.TechnicalManager);
    private readonly AppUser ahmed;
    private readonly AppUser mona;

    public QuotationNumberPersistenceTests()
    {
        connection.Open();
        options = new DbContextOptionsBuilder<InspectaDbContext>().UseSqlite(connection).Options;
        ahmed = AppUser.Create("ahmed@example.com", "Ahmed", UserRole.Coordinator, managerId: manager.Id);
        mona = AppUser.Create("mona@example.com", "Mona", UserRole.Coordinator, managerId: manager.Id);
        using var db = Context();
        db.Database.EnsureCreated();
        db.Users.AddRange(manager, ahmed, mona);
        db.SaveChanges();
    }

    public void Dispose() => connection.Dispose();

    private InspectaDbContext Context() => new(options, new CurrentTenant(new HttpContextAccessor
    {
        HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("role", "admin")], "test")) }
    }));

    private (InspectionRequest Request, Quote Quote) Seed(
        AppUser coordinator, string? number, DateTimeOffset? createdAt = null, bool sent = false, Guid? companyId = null)
    {
        var request = InspectionRequest.Create("Client", "Cairo", null, [RequestItem.Create("Crane", 1)], coordinator.Id, managerId: companyId ?? manager.Id);
        request.TransitionTo(JobStatus.QuoteDraft, coordinator.Id);
        var quote = Quote.Create(request.Id, 1, 0, DateTimeOffset.UtcNow.AddDays(14), coordinator.Id, requestNumber: number, createdAt: createdAt);
        using var db = Context();
        db.Requests.Add(request);
        db.Quotes.Add(quote);
        db.SaveChanges();
        if (sent) db.Database.ExecuteSql($"UPDATE Quotes SET SentAt = '2026-12-01 00:00:00+00:00' WHERE Id = {quote.Id}");
        return (request, quote);
    }

    /// <summary>The real repository, with a colleague who saves just before each of the first saves.</summary>
    private sealed class ColleagueFirst(IQuotationNumberRepository real, Queue<Action> colleague) : IQuotationNumberRepository
    {
        public Task<bool> TrySaveAsync(TakenQuotationNumber? added, CancellationToken cancellationToken = default)
        {
            if (colleague.TryDequeue(out var save)) save();
            return real.TrySaveAsync(added, cancellationToken);
        }

        public Task<QuotationNumberFormat?> GetFormatAsync(Guid companyId, CancellationToken cancellationToken = default) => real.GetFormatAsync(companyId, cancellationToken);
        public Task SaveFormatAsync(QuotationNumberFormat format, CancellationToken cancellationToken = default) => real.SaveFormatAsync(format, cancellationToken);
        public Task<IReadOnlyList<TakenNumberRow>> ListAsync(Guid companyId, CancellationToken cancellationToken = default) => real.ListAsync(companyId, cancellationToken);
        public Task<IReadOnlyList<TakenQuotationNumber>> ListOfRequestAsync(Guid companyId, Guid requestId, CancellationToken cancellationToken = default) => real.ListOfRequestAsync(companyId, requestId, cancellationToken);
        public Task<TakenQuotationNumber?> FindAsync(Guid companyId, string key, CancellationToken cancellationToken = default) => real.FindAsync(companyId, key, cancellationToken);
        public void Add(TakenQuotationNumber number) => real.Add(number);
        public void Remove(TakenQuotationNumber number) => real.Remove(number);
    }

    private static QuoteService Service(InspectaDbContext db, params Action[] colleague)
    {
        var quotes = new EfQuoteRepository(db);
        var users = new EfUserRepository(db);
        return new QuoteService(
            quotes, new EfRequestRepository(db), null!, null!, new EfOutboundEmailRepository(db), users,
            numbers: new QuotationNumberService(new ColleagueFirst(new EfQuotationNumberRepository(db), new Queue<Action>(colleague)), quotes, users));
    }

    private Task SetFormat() => new EfQuotationNumberRepository(Context()).SaveFormatAsync(Format());

    private QuotationNumberFormat Format()
    {
        var format = QuotationNumberFormat.Create(manager.Id);
        format.Update("INT-{number}", 614, false, 1, null, new DateOnly(2026, 12, 31));
        return format;
    }

    private Action Takes(AppUser who, string number) => () =>
    {
        using var db = Context();
        db.TakenQuotationNumbers.Add(TakenQuotationNumber.Create(manager.Id, number, Guid.NewGuid(), who.Id, Format()));
        db.SaveChanges();
    };

    private static UpdateQuoteRequest Save(InspectionRequest request, string number, bool suggested) => new()
    {
        Items = [new UpdateQuoteItem { RequestItemId = request.Items.Single().Id, UnitPricePiastres = 5_000 }],
        ProposalNumber = number,
        ProposalNumberIsSuggested = suggested
    };

    [Fact]
    public async Task TwoPeopleSavingTheSuggestionAtTheSameMomentGetTwoNumbersAndNothingIsLost()
    {
        await SetFormat();
        var (request, quote) = Seed(ahmed, null);
        await using var db = Context();

        var saved = await Service(db, Takes(mona, "INT-614"), Takes(mona, "INT-615"))
            .UpdateAsync(request.Id, quote.Id, ahmed.Id, "coordinator", Save(request, "INT-614", suggested: true));

        Assert.Equal("INT-616", saved.ProposalNumber);
        Assert.Equal("INT-614", saved.ProposalNumberReplaced);
        await using var check = Context();
        Assert.Equal(["INT-614", "INT-615", "INT-616"], check.TakenQuotationNumbers.Select(item => item.Number).Order().ToArray());
        var stored = check.Quotes.Single();
        Assert.Equal("INT-616", stored.ProposalNumber);
        Assert.Equal(5_000, stored.AmountPiastres);
    }

    [Fact]
    public async Task ATypedNumberAColleagueSavesAtTheSameMomentIsRefusedAndNothingIsSaved()
    {
        await SetFormat();
        var (request, quote) = Seed(ahmed, null);
        await using var db = Context();

        var error = await Assert.ThrowsAsync<AuthException>(() => Service(db, Takes(mona, "INT-700"))
            .UpdateAsync(request.Id, quote.Id, ahmed.Id, "coordinator", Save(request, "INT-700", suggested: false)));

        Assert.Equal((409, "quotation_number_taken"), (error.StatusCode, error.Code));
        Assert.Contains("Mona", error.Message);
        await using var check = Context();
        Assert.Equal(string.Empty, check.Quotes.Single().ProposalNumber);
        Assert.Equal(mona.Id, check.TakenQuotationNumbers.Single().TakenById);
    }

    [Fact]
    public async Task SavingTheSameDraftTwiceAtOnceWithANewNumberIsNotAConflict()
    {
        var (request, quote) = Seed(ahmed, null);
        await using (var first = Context())
            await Service(first).UpdateAsync(request.Id, quote.Id, ahmed.Id, "coordinator", Save(request, "INT-1", suggested: false));
        await using var db = Context();

        var saved = await Service(db, () =>
        {
            using var other = Context();
            Service(other).UpdateAsync(request.Id, quote.Id, ahmed.Id, "coordinator", Save(request, "INT-2", suggested: false)).GetAwaiter().GetResult();
        }).UpdateAsync(request.Id, quote.Id, ahmed.Id, "coordinator", Save(request, "INT-2", suggested: false));

        Assert.Equal("INT-2", saved.ProposalNumber);
        await using var check = Context();
        Assert.Equal("INT-2", check.TakenQuotationNumbers.Single().Number);
    }

    [Fact]
    public async Task ADraftFromBeforeWithANumberAnotherRequestHasIsNotSentOrAccepted()
    {
        Seed(mona, "INT-55 rev01", DateTimeOffset.UtcNow.AddDays(-3), sent: true);
        var (request, quote) = Seed(ahmed, null);
        await using (var seed = Context())
        {
            var draft = seed.Quotes.Single(item => item.Id == quote.Id);
            draft.SetDraftDetails([new QuoteItem(request.Items.Single().Id, "Crane", 1, 5_000, "unit")], null, null, null, null, null, 14);
            draft.SetProposalNumber("int-55");
            seed.SaveChanges();
        }
        Backfill();

        foreach (var send in new[] { true, false })
        {
            await using var db = Context();
            var service = Service(db);
            var error = await Assert.ThrowsAsync<AuthException>(() => send
                ? service.SendAsync(request.Id, quote.Id, ahmed.Id, "coordinator")
                : service.AcceptAsync(request.Id, quote.Id, ahmed.Id, "coordinator"));
            Assert.Equal("quotation_number_taken", error.Code);
        }
    }

    private void Backfill()
    {
        using var db = Context();
        db.Database.ExecuteSqlRaw(QuotationNumberBackfill.RegisterExistingNumbers);
    }

    [Theory]
    [InlineData("INT/612/2026 rev01")]
    [InlineData("int/612/2026REV12")]
    [InlineData("INT/612/2026-rev01")]
    [InlineData("  INT / 612 / 2026 ")]
    [InlineData("INT-612-07")]
    [InlineData("PREV12")]
    [InlineData("rev01")]
    [InlineData("QT-2026-21DC80")]
    public void TheDataStepWritesTheNumbersInUseAsTheCodeDoes(string typed)
    {
        var (request, quote) = Seed(ahmed, typed);

        Backfill();

        using var db = Context();
        var taken = db.TakenQuotationNumbers.Single();
        Assert.Equal(TakenQuotationNumber.KeyOf(typed), taken.Key);
        Assert.Equal(TakenQuotationNumber.WithoutRevision(typed), taken.Number);
        Assert.Equal((manager.Id, request.Id, (Guid?)ahmed.Id), (taken.ManagerId, taken.RequestId, taken.TakenById));
        Assert.Equal(quote.CreatedAt, taken.TakenAt);
        Assert.Null(taken.Sequence);
    }

    [Fact]
    public void TheDataStepKeepsOneOwnerPerCompanyAndSkipsWhatIsNotAQuotationNumber()
    {
        var other = AppUser.Create("other@example.com", "Other", UserRole.TechnicalManager);
        using (var db = Context())
        {
            db.Users.Add(other);
            db.SaveChanges();
        }
        Seed(ahmed, "INT-55 rev01", DateTimeOffset.UtcNow.AddDays(-9));
        var (sent, _) = Seed(mona, "int-55 rev02", DateTimeOffset.UtcNow.AddDays(-2), sent: true);
        var (elsewhere, _) = Seed(ahmed, "INT-55", companyId: other.Id);
        Seed(ahmed, null);
        var (manDay, _) = Seed(ahmed, null);
        using (var db = Context())
        {
            var placeholder = Quote.CreateAccepted(manDay.Id, ahmed.Id, "MD");
            db.Quotes.RemoveRange(db.Quotes.Where(item => item.RequestId == manDay.Id));
            db.SaveChanges();
            db.Quotes.Add(placeholder);
            db.SaveChanges();
        }

        Backfill();
        Backfill();

        using var check = Context();
        var taken = check.TakenQuotationNumbers.ToList();
        Assert.Equal(2, taken.Count);
        Assert.Equal(sent.Id, taken.Single(item => item.ManagerId == manager.Id).RequestId);
        Assert.Equal(elsewhere.Id, taken.Single(item => item.ManagerId == other.Id).RequestId);
    }
}
