using Inspecta.Application.Contracts.Quotations;
using Inspecta.Application.Contracts.Requests;
using Inspecta.Application.Exceptions;
using Inspecta.Application.Pdf.Models;
using Inspecta.Domain.Entities;
using Inspecta.Domain.Enums;
using static Inspecta.Domain.Tests.QuotationTests;

namespace Inspecta.Domain.Tests;

/// <summary>Saving, reading, sending and printing a quotation whose pricing table the coordinator writes freely.</summary>
public sealed class QuotationTableTests
{
    private const string Number = "INT/417/2026 rev01";

    internal static PricingRowRequest Row(
        string? description, string? quantity = null, long? price = null, long? amount = null, string? word = null, string? unit = null, Guid? machine = null) => new()
    {
        RequestItemId = machine, Description = description, Unit = unit, Quantity = quantity, UnitPricePiastres = price, AmountPiastres = amount, AmountText = word
    };

    internal static PricingTableRequest Table(params PricingRowRequest[] rows) => new() { Rows = rows };

    private static readonly PricingRowRequest ManDayRow = Row("Man day for lifting", "3", 450_000, unit: "Day");
    private static readonly PricingRowRequest TransportRow = Row("Transportation to site", amount: 150_000, unit: "Lump sum");
    private static readonly PricingRowRequest IncludedRow = Row("Certificates", word: "Included");

    private static Task<QuoteResponse> Open(Fixture fixture) =>
        fixture.Service.CreateAsync(fixture.Request.Id, CoordinatorId, "coordinator", new CreateQuoteRequest());

    private static Task<QuoteResponse> Save(Fixture fixture, Guid quote, PricingTableRequest table, Func<UpdateQuoteRequest, UpdateQuoteRequest>? also = null)
    {
        var update = new UpdateQuoteRequest { Table = table, ProposalNumber = Number };
        return fixture.Service.UpdateAsync(fixture.Request.Id, quote, CoordinatorId, "coordinator", also?.Invoke(update) ?? update);
    }

    private static UpdateQuoteRequest EarlierSave(Fixture fixture) => new()
    {
        ProposalNumber = Number,
        Items =
        [
            new UpdateQuoteItem { RequestItemId = fixture.Crane.Id, UnitPricePiastres = 1_200_000 },
            new UpdateQuoteItem { RequestItemId = fixture.Receiver.Id, UnitPricePiastres = 850_000 }
        ]
    };

    private static Task<QuoteEmailPreviewResponse> Preview(Fixture fixture, Guid quote) =>
        fixture.Service.PreviewEmailAsync(fixture.Request.Id, quote, "send", CoordinatorId, "coordinator");

    private static Task<QuoteResponse> Send(Fixture fixture, Guid quote) =>
        fixture.Service.SendAsync(fixture.Request.Id, quote, CoordinatorId, "coordinator");

    private static async Task<QuoteSummaryResponse> ListRow(Fixture fixture, string role = "coordinator", Guid? actor = null)
    {
        fixture.Quotes.RequestOf = _ => fixture.Request;
        return Assert.Single(await fixture.Service.ListVisibleAsync(actor ?? CoordinatorId, role, new QuoteListQuery()));
    }

    [Fact]
    public async Task ANewDraftOpensWithTheRequestsLinesInTheTable()
    {
        var fixture = new Fixture();

        var table = (await Open(fixture)).Table!;

        Assert.False(table.IsSaved);
        Assert.Equal(["No.", "Description of service", "Unit", "Qty", "Unit price"], table.Headings);
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal(fixture.Crane.Id, table.Rows[0].RequestItemId);
        Assert.Equal("Mobile crane - Liebherr LTM 1100", table.Rows[0].Description);
        Assert.Equal("1", table.Rows[0].Quantity);
        Assert.Equal("Per Visit", table.Rows[0].Unit);
        Assert.Equal([1, 2], table.RowsWithoutAmount);
        Assert.Equal("EGP", table.Currency);
        Assert.Equal(["EGP", "USD", "EUR", "GBP", "SAR", "AED"], table.Currencies);
    }

    [Fact]
    public async Task RowsAreSavedAsTypedAndTheRequestKeepsItsMachines()
    {
        var fixture = new Fixture();
        var quote = await Open(fixture);

        var saved = await Save(fixture, quote.Id, Table(ManDayRow, TransportRow, IncludedRow) with { Headings = [null, "Item", "", "", ""] });

        Assert.True(saved.Table!.IsSaved);
        Assert.Equal("Item", saved.Table.Headings[1]);
        Assert.Equal(
            [
                new PricingRowResponse(null, "Man day for lifting", "Day", "3", 450_000, null, null, null, 1_350_000),
                new PricingRowResponse(null, "Transportation to site", "Lump sum", "", null, null, 150_000, null, 150_000),
                new PricingRowResponse(null, "Certificates", "", "", null, null, null, "Included", 0)
            ], saved.Table.Rows);
        Assert.Empty(saved.Table.RowsWithoutAmount);
        Assert.Equal(1_500_000, saved.SubtotalPiastres);
        Assert.Equal(2, fixture.Request.Items.Count);
        Assert.Equal(0, saved.TotalUnits);
        Assert.Equal([fixture.Crane.Id, fixture.Receiver.Id], saved.MachinesToAdd!.Select(machine => machine.RequestItemId));
    }

    [Fact]
    public async Task TheCurrencyIsSavedForTheWholeQuotation()
    {
        var fixture = new Fixture();
        var quote = await Open(fixture);

        Assert.Equal("EGP", (await Save(fixture, quote.Id, Table(TransportRow))).Currency);
        var dollars = await Save(fixture, quote.Id, Table(TransportRow) with { Currency = "usd" });

        Assert.Equal("USD", dollars.Currency);
        Assert.Equal("USD", dollars.Table!.Currency);
        Assert.Equal(150_000, dollars.AmountPiastres);
        Assert.Equal("USD", (await ListRow(fixture)).Currency);
        // A save that leaves it out must not turn dollars into pounds; an empty one is the usual currency.
        Assert.Equal("USD", (await Save(fixture, quote.Id, Table(TransportRow))).Currency);
        Assert.Equal("EGP", (await Save(fixture, quote.Id, Table(TransportRow) with { Currency = "" })).Currency);
    }

    [Fact]
    public async Task AWrongTableChangesNothing()
    {
        var fixture = new Fixture();
        var quote = await Open(fixture);
        await Save(fixture, quote.Id, Table(TransportRow));

        foreach (var (wrong, message) in new[]
        {
            (Table(ManDayRow) with { Currency = "KWD" }, "Choose a currency from the list."),
            (Table(ManDayRow) with { Headings = ["only one"] }, "5 headings"),
            (Table(ManDayRow, Row("Crane", amount: -5)), "Row 2: The amount cannot be negative."),
            (Table(ManDayRow, Row("Crane", word: "5000")), "Row 2: Write the amount as a number.")
        })
        {
            var refused = await Assert.ThrowsAsync<ArgumentException>(() => Save(fixture, quote.Id, wrong, update => update with { ProposalNumber = "INT/999" }));
            Assert.Contains(message, refused.Message, StringComparison.Ordinal);
        }

        var kept = await fixture.Service.GetAsync(fixture.Request.Id, quote.Id, CoordinatorId, "coordinator");
        Assert.Equal("Transportation to site", Assert.Single(kept.Table!.Rows).Description);
        Assert.Equal(Number, kept.ProposalNumber);
    }

    [Fact]
    public async Task AnInspectorSeesNoMoneyInTheList()
    {
        var fixture = new Fixture();
        var quote = await Open(fixture);
        await Save(fixture, quote.Id, Table(TransportRow) with { Currency = "USD" });
        await Send(fixture, quote.Id);
        await fixture.Service.AcceptAsync(fixture.Request.Id, quote.Id, CoordinatorId, "coordinator");
        var inspector = Guid.NewGuid();
        fixture.Request.AssignInspector(inspector, DateTimeOffset.UtcNow.AddDays(1), CoordinatorId);

        var row = await ListRow(fixture, "inspector", inspector);

        Assert.Null(row.AmountPiastres);
        Assert.Null(row.Currency);
    }

    [Fact]
    public async Task ASaveWithNeitherItemsNorATableIsRefused()
    {
        var fixture = new Fixture();
        var quote = await Open(fixture);

        await Assert.ThrowsAsync<ArgumentException>(() => fixture.Service.UpdateAsync(
            fixture.Request.Id, quote.Id, CoordinatorId, "coordinator", new UpdateQuoteRequest { ProposalNumber = Number }));
    }

    [Fact]
    public async Task TheEarlierSaveStillWorksAndPrintsTheEarlierWay()
    {
        var fixture = new Fixture();
        var quote = await Open(fixture);

        var saved = await fixture.Service.UpdateAsync(fixture.Request.Id, quote.Id, CoordinatorId, "coordinator", EarlierSave(fixture));

        Assert.Equal(1_200_000 + 4 * 850_000, saved.AmountPiastres);
        Assert.False(saved.Table!.IsSaved);
        Assert.Equal(5, saved.TotalUnits);
    }

    [Fact]
    public async Task TheEarlierSaveCannotWipeATable()
    {
        var fixture = new Fixture();
        var quote = await Open(fixture);
        await Save(fixture, quote.Id, Table(TransportRow));

        var refused = await Assert.ThrowsAsync<AuthException>(() =>
            fixture.Service.UpdateAsync(fixture.Request.Id, quote.Id, CoordinatorId, "coordinator", EarlierSave(fixture)));

        Assert.Equal("pricing_table_used", refused.Code);
        Assert.Equal(409, refused.StatusCode);
        var kept = await fixture.Service.GetAsync(fixture.Request.Id, quote.Id, CoordinatorId, "coordinator");
        Assert.Single(kept.Table!.Rows);
        Assert.Equal(150_000, kept.AmountPiastres);
    }

    [Fact]
    public async Task AnEmptyRowIsDroppedAndNoRowsIsRefused()
    {
        var fixture = new Fixture();
        var quote = await Open(fixture);

        var saved = await Save(fixture, quote.Id, Table(Row("  "), TransportRow, Row(null, "", word: " ")));
        Assert.Single(saved.Table!.Rows);
        await Assert.ThrowsAsync<ArgumentException>(() => Save(fixture, quote.Id, Table(Row(" "))));
        await Assert.ThrowsAsync<ArgumentException>(() => Save(fixture, quote.Id, Table(Enumerable.Repeat(TransportRow, 101).ToArray())));
    }

    [Fact]
    public async Task AMachineOfAnotherRequestBecomesAFreeRow()
    {
        var fixture = new Fixture();
        var quote = await Open(fixture);

        var saved = await Save(fixture, quote.Id, Table(Row("Somebody's crane", amount: 5, machine: Guid.NewGuid()), Row("Our crane", amount: 5, machine: fixture.Crane.Id)));

        Assert.Null(saved.Table!.Rows[0].RequestItemId);
        Assert.Equal(fixture.Crane.Id, saved.Table.Rows[1].RequestItemId);
        Assert.Equal("13351021", saved.Items![1].PrNumber);
        Assert.Equal("Mobile crane", saved.Items[1].Type);
    }

    [Fact]
    public async Task ARowWithoutAnAmountStaysInTheDraftAndStopsSendingByItsNumber()
    {
        var fixture = new Fixture();
        var quote = await Open(fixture);

        var saved = await Save(fixture, quote.Id, Table(TransportRow, Row("Load test", "two", 100), Row(null, amount: 5)));

        Assert.Equal([2], saved.Table!.RowsWithoutAmount);
        var refused = await Assert.ThrowsAsync<ArgumentException>(() => Send(fixture, quote.Id));
        Assert.Contains("Row 2 has no amount. Write one, or a word such as Included.", refused.Message, StringComparison.Ordinal);
        Assert.Contains("Row 3 has no description.", refused.Message, StringComparison.Ordinal);
        var preview = await Preview(fixture, quote.Id);
        Assert.False(preview.CanSend);
        Assert.Contains("Row 2 has no amount. Write one, or a word such as Included.", preview.Blockers);
        await Assert.ThrowsAsync<ArgumentException>(() => fixture.Service.AcceptAsync(fixture.Request.Id, quote.Id, CoordinatorId, "coordinator"));
    }

    [Fact]
    public async Task OnlyWordsIsNotAPrice()
    {
        var fixture = new Fixture();
        var quote = await Open(fixture);
        await Save(fixture, quote.Id, Table(IncludedRow, IncludedRow));

        var refused = await Assert.ThrowsAsync<ArgumentException>(() => Send(fixture, quote.Id));

        Assert.Equal("Add a price to at least one row.", refused.Message);
    }

    [Fact]
    public async Task ARevisionCopiesTheRowsAndHeadings()
    {
        var fixture = new Fixture();
        var quote = await Open(fixture);
        // Two rows of one machine: the earlier way of copying prices could not hold them.
        await Save(fixture, quote.Id,
            Table(Row("Crane, visual", amount: 100, machine: fixture.Crane.Id), Row("Crane, load test", amount: 200, machine: fixture.Crane.Id), IncludedRow)
                with { Currency = "USD", Headings = ["", "Service", "", "", ""] });
        var sent = await Send(fixture, quote.Id);

        var revision = await Open(fixture);

        Assert.Equal(2, revision.Version);
        Assert.True(revision.Table!.IsSaved);
        Assert.Equal(sent.Table!.Rows, revision.Table.Rows);
        Assert.Equal("Service", revision.Table.Headings[1]);
        Assert.Equal("USD", revision.Currency);
        Assert.Equal(300, revision.AmountPiastres);
    }

    [Fact]
    public async Task SavingTheRequestLeavesAWrittenTableAloneAndOffersTheNewMachine()
    {
        var fixture = new Fixture();
        var quote = await Open(fixture);
        await Save(fixture, quote.Id, Table(Row("The crane", amount: 5, machine: fixture.Crane.Id), Row("The receivers", amount: 5, machine: fixture.Receiver.Id)) with { Currency = "USD" });

        var saved = await fixture.Service.SaveRequestAndPrepareQuotationAsync(fixture.Request.Id, CoordinatorId, "coordinator", new UpdateRequestDetailsRequest
        {
            ClientName = "Delta Cement", Location = "Industrial City", PrepareQuotation = true,
            Items =
            [
                new SaveRequestItem { Id = fixture.Crane.Id, Name = fixture.Crane.Name, Type = "Mobile crane", Quantity = 1 },
                new SaveRequestItem { Id = fixture.Receiver.Id, Name = fixture.Receiver.Name, Type = "Air receiver", Quantity = 4 },
                // Only lifting accessories are counted in numbers; every other machine is one unit.
                new SaveRequestItem { Name = "Chain Sling grade 4", Type = "Chain sling", Quantity = 2 }
            ]
        });

        var draft = saved.Quotation!;
        Assert.Equal(quote.Id, draft.Id);
        Assert.Equal(["The crane", "The receivers"], draft.Table!.Rows.Select(row => row.Description));
        Assert.Equal("USD", draft.Currency);
        Assert.Equal("Delta Cement", draft.ClientName);
        var offered = Assert.Single(draft.MachinesToAdd!);
        Assert.Equal(("Chain Sling grade 4", "Each", 2), (offered.Description, offered.Unit, offered.Quantity));
    }

    [Fact]
    public async Task AMachineTakenOutOfTheJobDoesNotStopTheDraft()
    {
        var fixture = new Fixture();
        var quote = await Open(fixture);
        var rows = Table(Row("The crane", amount: 5, machine: fixture.Crane.Id), TransportRow);
        await Save(fixture, quote.Id, rows);
        fixture.Request.RemoveItem(fixture.Crane.Id);

        await Save(fixture, quote.Id, rows);

        Assert.NotNull((await Send(fixture, quote.Id)).SentAt);
    }

    [Fact]
    public async Task AManDayMissingFromTheTableWarns()
    {
        const string warning = "The request asks for a man day and the table has no row for it.";
        var fixture = new Fixture();
        var quote = await Open(fixture);
        await Save(fixture, quote.Id, Table(TransportRow), update => update with { ScopeOfWork = ["Visit"] });
        Assert.Empty((await Preview(fixture, quote.Id)).Warnings!);

        fixture.Request.SetManDay(2);

        var preview = await Preview(fixture, quote.Id);
        Assert.Contains(warning, preview.Warnings!);
        Assert.True(preview.CanSend);
        await Save(fixture, quote.Id, Table(TransportRow, ManDayRow));
        Assert.DoesNotContain(warning, (await Preview(fixture, quote.Id)).Warnings!);
    }

    [Fact]
    public async Task TheScopeIsSuggestedOnceWithoutPrices()
    {
        var fixture = new Fixture();
        var quote = await Open(fixture);

        Assert.Equal(["1 x Mobile crane - Liebherr LTM 1100 (PR 13351021)", "4 x Air receiver - 3000 L"], quote.SuggestedScope);
        Assert.Empty(quote.ScopeOfWork!);
        Assert.Empty((await Save(fixture, quote.Id, Table(TransportRow))).SuggestedScope!);
    }

    [Fact]
    public async Task AnEmptyScopeWarnsAndDoesNotBlock()
    {
        var fixture = new Fixture();
        var quote = await Open(fixture);
        await Save(fixture, quote.Id, Table(TransportRow));

        var preview = await Preview(fixture, quote.Id);

        Assert.True(preview.CanSend);
        Assert.Equal(["The scope of work is empty: its page will show only the title."], preview.Warnings);
    }

    private static async Task<QuotationPdfModel> PdfModel(Fixture fixture, Guid quote)
    {
        await fixture.Service.GetPdfAsync(fixture.Request.Id, quote, CoordinatorId, "coordinator");
        return fixture.Pdf.LastModel!;
    }

    [Fact]
    public async Task ThePdfModelCarriesTheTableAsWritten()
    {
        var fixture = new Fixture();
        var quote = await Open(fixture);
        await Save(fixture, quote.Id, Table(ManDayRow, TransportRow, IncludedRow, Row("Not priced yet")) with { Headings = ["", "Item", "", "", ""], Currency = "USD" });

        var model = await PdfModel(fixture, quote.Id);

        Assert.Equal(["No.", "Item", "Unit", "Qty", "Unit price"], model.Headings);
        Assert.Equal("USD", model.Currency);
        Assert.Equal(
            [
                new QuotationPdfCells("Day", "3", "4,500", "USD", "13,500", 1_350_000),
                new QuotationPdfCells("Lump sum", "", "", "USD", "1,500", 150_000),
                new QuotationPdfCells("", "", "", "", "Included", 0),
                new QuotationPdfCells("", "", "", "", "—", 0)
            ], model.Items.Select(item => item.Cells));
        Assert.Equal([1_350_000L, 150_000L, 0L, 0L], model.Items.Select(item => item.TotalPiastres!.Value));
    }

    [Fact]
    public async Task AQuotationWithoutATableHasNoHeadingsInThePdfModel()
    {
        var fixture = new Fixture();
        var quote = await Open(fixture);
        await fixture.Service.UpdateAsync(fixture.Request.Id, quote.Id, CoordinatorId, "coordinator", EarlierSave(fixture));

        var model = await PdfModel(fixture, quote.Id);

        Assert.Null(model.Headings);
        Assert.All(model.Items, item => Assert.Null(item.Cells));
        Assert.Equal(4 * 850_000, model.Items[1].TotalPiastres);
    }

    [Fact]
    public async Task TheEmailListsTheRowsAsWritten()
    {
        var fixture = new Fixture();
        var quote = await Open(fixture);
        await Save(fixture, quote.Id, Table(ManDayRow, TransportRow, Row("Load test\nof the crane", "1", 100)) with { Currency = "USD" },
            update => update with { DiscountPercent = 10, VatPercent = 14 });

        var body = (await Preview(fixture, quote.Id)).Body!.ReplaceLineEndings("\n");

        Assert.Contains("- Man day for lifting x 3\n- Transportation to site\n- Load test of the crane x 1\n\n", body);
        Assert.Contains("Total: 15,001.00 USD\n", body);
        Assert.Contains("Total including VAT: ", body);
        Assert.DoesNotContain("EGP", body);
    }

    [Fact]
    public async Task TheEmailOfAnEarlierQuotationIsUnchanged()
    {
        var fixture = new Fixture();
        var quote = await Open(fixture);
        await fixture.Service.UpdateAsync(fixture.Request.Id, quote.Id, CoordinatorId, "coordinator", EarlierSave(fixture));

        var body = (await Preview(fixture, quote.Id)).Body!.ReplaceLineEndings("\n");

        Assert.Contains("for:\n\n- Mobile crane - Liebherr LTM 1100 x 1\n- Air receiver - 3000 L x 4\n\nTotal: 46,000.00 EGP\nValid for ", body);
    }

    [Fact]
    public async Task TheSubjectNamesMachinesOnly()
    {
        var fixture = new Fixture();
        var quote = await Open(fixture);
        Assert.Equal("Mobile crane, Air receiver", quote.SuggestedSubject);

        Assert.Equal("Mobile crane", (await Save(fixture, quote.Id, Table(Row("The crane", amount: 5, machine: fixture.Crane.Id), TransportRow))).SuggestedSubject);
        Assert.Equal("Inspection services", (await Save(fixture, quote.Id, Table(TransportRow))).SuggestedSubject);
    }
}
