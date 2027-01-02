using System.Text.Json;
using Inspecta.Application.Contracts.Executive;
using Inspecta.Application.Executive;
using Inspecta.Application.Interfaces;
using Inspecta.Application.Services;
using Inspecta.Domain.Entities;
using Inspecta.Domain.Enums;

namespace Inspecta.Domain.Tests;

/// <summary>
/// No manager figure adds two currencies. Every screen is asked twice over the same company, once with pounds only and once with dollar invoices and a dollar
/// quotation beside them: the sums must be the same, and the dollars must stand apart.
/// </summary>
public sealed class ExecutiveCurrencyTests
{
    private static readonly DateOnly Today = InvoiceCalendar.Today();
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly Guid Steel = Guid.NewGuid();
    private static readonly Guid Export = Guid.NewGuid();
    private static readonly MoneyInCurrency Dollars = new("USD", 500_000, 200_000, 1_200_000, 700_000);

    private static DateTimeOffset At(int daysAgo) => new(Today.AddDays(-daysAgo).ToDateTime(new TimeOnly(10, 0)), TimeSpan.FromHours(2));

    private static ExecInvoice Invoice(string number, Guid client, string name, long total, int ageDays, InvoiceStage stage, string currency, long paidToday = 0) =>
        new(Guid.NewGuid(), number, Company, Guid.NewGuid(), client, name, total, At(ageDays), stage, false,
            paidToday > 0 ? [new ExecPayment(Today, paidToday, At(0), null)] : [], [new ExecInvoiceEvent(InvoiceEventKind.Created, At(ageDays), null)], Currency: currency);

    private static readonly ExecInvoice[] Pounds =
    [
        Invoice("P-OLD", Steel, "Steel", 900_000, 70, InvoiceStage.WithFinance, "EGP", 100_000),
        Invoice("P-NEW", Steel, "Steel", 400_000, 0, InvoiceStage.Open, "EGP"),
        Invoice("P-PAID", Steel, "Steel", 300_000, 5, InvoiceStage.WithFinance, "EGP", 300_000)
    ];

    private static readonly ExecInvoice[] InDollars =
    [
        Invoice("D-OLD", Export, "Export", 900_000, 70, InvoiceStage.WithFinance, "USD", 200_000),
        Invoice("D-NEW", Export, "Export", 500_000, 0, InvoiceStage.Open, "USD")
    ];

    private static ExecRequest Waiting(Guid client, JobStatus status) =>
        new(Guid.NewGuid(), Company, client, "Client", RequestKind.Standard, RequestTriage.Request, status, null, null, null, At(20), null, 1, [], [new ExecTransition(null, status, At(2), Guid.NewGuid())]);

    private static ExecQuote Quotation(Guid request, long total, string currency, int validForDays = 60) =>
        new(Guid.NewGuid(), request, 1, QuoteStatus.Open, At(15), null, null, At(-validForDays), false, total, null, currency);

    private static ExecutiveData Data(bool withDollars)
    {
        var pounds = Waiting(Steel, JobStatus.QuoteSent);
        var dollars = Waiting(Export, JobStatus.QuoteSent);
        return new ExecutiveData(
            withDollars ? [.. Pounds, .. InDollars] : Pounds,
            [pounds, dollars],
            withDollars ? [Quotation(pounds.Id, 50_000, "EGP"), Quotation(dollars.Id, 70_000, "USD")] : [Quotation(pounds.Id, 50_000, "EGP")],
            [], [], [new ExecClient(Steel, "Steel", null, false, At(400), null, []), new ExecClient(Export, "Export", null, false, At(400), null, [])], []);
    }

    private sealed class Source(ExecutiveData data) : IExecutiveDataSource
    {
        public Task<ExecutiveData> LoadAsync(Guid? requestedManagerId, CancellationToken cancellationToken = default) => Task.FromResult(data);
    }

    private sealed class NoTargets : IExecutiveTargetsRepository
    {
        public Task<ExecutiveTargets?> GetAsync(Guid managerId, bool tracking, CancellationToken cancellationToken = default) => Task.FromResult<ExecutiveTargets?>(null);
        public Task AddAsync(ExecutiveTargets targets, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task SaveAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private static readonly ExecutiveService PoundsOnly = new(new NoTargets(), new Source(Data(false)));
    private static readonly ExecutiveService Both = new(new NoTargets(), new Source(Data(true)));
    private static readonly ExecutiveQuery Query = new(Today.AddDays(-9), Today, Company, null);

    private static void AssertSame<T>(T expected, T actual) => Assert.Equal(JsonSerializer.Serialize(expected), JsonSerializer.Serialize(actual));

    [Fact]
    public async Task The_money_screen_adds_pounds_only_and_lists_the_dollars_apart()
    {
        var before = await PoundsOnly.MoneyAsync(Query);
        var after = await Both.MoneyAsync(Query);

        Assert.Equal(1_200_000, before.Kpis.Outstanding.TotalPiastres);
        Assert.Empty(before.OtherCurrencies!);
        AssertSame(before with { OtherCurrencies = null }, after with { OtherCurrencies = null });
        Assert.Equal([Dollars], after.OtherCurrencies);
    }

    [Fact]
    public async Task Today_adds_pounds_only_and_lists_the_dollars_apart()
    {
        var before = await PoundsOnly.TodayAsync(Query);
        var after = await Both.TodayAsync(Query);

        AssertSame(before.Kpis, after.Kpis);
        AssertSame(before.Monthly, after.Monthly);
        Assert.Empty(before.OtherCurrencies!);
        Assert.Equal([Dollars], after.OtherCurrencies);
        Assert.Contains(after.Decisions, item => item is { TitleCode: "invoice_unpaid_old", ClientName: "Export", AmountPiastres: 700_000, Currency: "USD" });
        Assert.Contains(after.Decisions, item => item is { TitleCode: "invoice_unpaid_old", ClientName: "Steel", AmountPiastres: 800_000, Currency: "EGP" });
    }

    [Fact]
    public async Task The_finance_overview_adds_pounds_only_and_still_lists_the_dollar_invoices()
    {
        var before = await PoundsOnly.FinanceOverviewAsync(Query);
        var after = await Both.FinanceOverviewAsync(Query);

        AssertSame(before.Money with { OtherCurrencies = null }, after.Money with { OtherCurrencies = null });
        AssertSame(before.NotHandedOver, after.NotHandedOver);
        Assert.Equal([Dollars], after.OtherCurrencies);
        Assert.Equal(["D-OLD USD", "P-OLD EGP"], after.OldUnpaid.Select(item => $"{item.Number} {item.Currency}").Order());
        Assert.Contains(after.LatestPayments, item => item is { InvoiceNumber: "D-OLD", AmountPiastres: 200_000, Currency: "USD" });
    }

    [Fact]
    public void Ready_to_close_lists_and_counts_a_dollar_invoice_and_adds_only_pounds()
    {
        var ready = FinanceFigures.ReadyToClose(
            [Pounds[2], Invoice("D-PAID", Export, "Export", 80_000, 9, InvoiceStage.WithFinance, "USD", 80_000)], Today, 5);

        Assert.Equal((2, 300_000L), (ready.Count, ready.TotalPiastres));
        Assert.Equal(["D-PAID USD", "P-PAID EGP"], ready.Items.Select(item => $"{item.Number} {item.Currency}"));
    }

    [Fact]
    public async Task A_client_who_owes_only_dollars_owes_no_pounds_and_still_needs_watching()
    {
        var before = await PoundsOnly.ClientsAsync(Query, null, null, 1, 50);
        var after = await Both.ClientsAsync(Query, null, null, 1, 50);

        AssertSame(before.Items.Single(row => row.Name == "Steel"), after.Items.Single(row => row.Name == "Steel"));
        var export = after.Items.Single(row => row.Name == "Export");
        Assert.Equal((0L, 0L, 0L, ClientHealth.Watch), (export.InvoicedYtdPiastres, export.OwedPiastres, export.OlderThan60Piastres, export.Health));
        var apart = Assert.Single(export.OtherCurrencies!);
        Assert.Equal(("USD", 1_200_000L, 700_000L), (apart.Currency, apart.OwedPiastres, apart.OlderThan60Piastres));

        var page = (await Both.ClientAsync(Query, Export))!;
        Assert.Equal(export.OtherCurrencies, page.OtherCurrencies);
        Assert.Equal(0, page.Revenue.OwedPiastres);
        Assert.All(page.Invoices, invoice => Assert.Equal("USD", invoice.Currency));
    }

    [Fact]
    public async Task Unanswered_quotations_are_all_counted_and_only_pounds_are_added()
    {
        var work = (await Both.WorkAsync(Query, 1, 50)).Quotations;
        Assert.Equal((2, 50_000L), (work.UnansweredOver14, work.UnansweredOver14Piastres));

        var row = (await Both.TodayAsync(Query)).Decisions.Single(item => item.TitleCode == "quotations_unanswered");
        Assert.StartsWith("2 ", row.Title, StringComparison.Ordinal);
        Assert.Equal((50_000L, "EGP"), (row.AmountPiastres, row.Currency));
    }

    [Fact]
    public void A_countered_or_expiring_quotation_and_a_dollar_invoice_keep_their_currency()
    {
        var countered = Waiting(Export, JobStatus.ClientCountered);
        var decision = Assert.Single(DecisionBuilder.Build([], [countered], [Quotation(countered.Id, 70_000, "USD")], [], [], [], Today));
        Assert.Equal((70_000L, "USD"), (decision.AmountPiastres, decision.Currency));

        var expiring = Waiting(Export, JobStatus.QuoteSent);
        var data = Data(true) with { Requests = [expiring], Quotes = [Quotation(expiring.Id, 70_000, "USD", 3)] };
        Assert.Equal((70_000L, "USD"), (Assert.Single(ActivityBuilder.Upcoming(data, Today)).AmountPiastres, ActivityBuilder.Upcoming(data, Today)[0].Currency));

        var events = ActivityBuilder.Events(data);
        Assert.Contains(events, item => item is { Code: "invoice_created", AmountPiastres: 500_000, Currency: "USD" });
        Assert.Contains(events, item => item is { Code: "payment_recorded", AmountPiastres: 200_000, Currency: "USD" });
        Assert.Contains(events, item => item is { Code: "invoice_created", AmountPiastres: 400_000, Currency: "EGP" });
    }

    [Fact]
    public void The_three_biggest_old_invoices_are_chosen_in_each_currency()
    {
        var invoices = Enumerable.Range(1, 4).SelectMany(index => new[]
        {
            Invoice($"P{index}", Steel, "Steel", 1_000_000 * index, 70, InvoiceStage.WithFinance, "EGP"),
            Invoice($"D{index}", Export, "Export", 1_000 * index, 70, InvoiceStage.WithFinance, "USD")
        }).ToList();

        var rows = DecisionBuilder.Build(invoices, [], [], [], [], [], Today);

        Assert.Equal([4_000L, 3_000L, 2_000L], rows.Where(row => row.Currency == "USD").Select(row => row.AmountPiastres!.Value));
        Assert.Equal([4_000_000L, 3_000_000L, 2_000_000L], rows.Where(row => row.Currency == "EGP").Select(row => row.AmountPiastres!.Value));
    }
}
