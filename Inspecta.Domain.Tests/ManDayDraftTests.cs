using Inspecta.Application.Contracts.Quotations;
using Inspecta.Application.Contracts.Requests;
using Inspecta.Application.Exceptions;
using Inspecta.Application.Services;
using Inspecta.Domain.Entities;
using Inspecta.Domain.Enums;
using static Inspecta.Domain.Tests.QuotationTableTests;
using static Inspecta.Domain.Tests.QuotationTests;

namespace Inspecta.Domain.Tests;

/// <summary>The quotation of a man day is written, sent and answered while the job is already with the inspector, and never moves the job.</summary>
public sealed class ManDayDraftTests
{
    private const string Number = "INT/700/2027 rev01";
    private static readonly Guid Inspector = Guid.NewGuid();

    public static TheoryData<JobStatus> JobStages => new()
    {
        JobStatus.Assigned, JobStatus.InProgress, JobStatus.CertificateSubmitted, JobStatus.SentToClient
    };

    private static readonly JobStatus[] Work =
        [JobStatus.Assigned, JobStatus.TaskAccepted, JobStatus.InProgress, JobStatus.CertificateSubmitted, JobStatus.CertificateApproved, JobStatus.SentToClient];

    private static void WorkUntil(InspectionRequest job, JobStatus stage)
    {
        while (job.Status != stage) job.TransitionTo(Work[Array.IndexOf(Work, job.Status) + 1], Inspector);
    }

    private static InspectionRequest ManDay(JobStatus stage)
    {
        var job = InspectionRequest.CreateManDay("Al Noor", "Cairo", Guid.NewGuid(), ManagerId, CoordinatorId, Inspector, DateTimeOffset.UtcNow.AddDays(1));
        WorkUntil(job, stage);
        return job;
    }

    /// <summary>A man day as the earlier screen makes it: the job and its version 1 placeholder, no quotation.</summary>
    private static async Task<(Fixture Fixture, Quote Placeholder)> Earlier(JobStatus stage)
    {
        var fixture = new Fixture(ManDay(stage));
        fixture.Quotes.RequestOf = _ => fixture.Request;
        var placeholder = Quote.CreateAccepted(fixture.Request.Id, CoordinatorId, "MD", "Al Noor", "Man day");
        await fixture.Quotes.AddAsync(placeholder);
        return (fixture, placeholder);
    }

    private static async Task<(Fixture Fixture, Quote Placeholder, QuoteResponse Quote)> WithDraft(JobStatus stage)
    {
        var (fixture, placeholder) = await Earlier(stage);
        return (fixture, placeholder, await Open(fixture));
    }

    private static Task<QuoteResponse> Open(Fixture fixture) =>
        fixture.Service.CreateAsync(fixture.Request.Id, CoordinatorId, "coordinator", new CreateQuoteRequest());

    private static Task<QuoteResponse> Save(Fixture fixture, Guid quote, params PricingRowRequest[] rows) =>
        fixture.Service.UpdateAsync(fixture.Request.Id, quote, CoordinatorId, "coordinator", new UpdateQuoteRequest
        {
            ProposalNumber = Number, Table = Table(rows.Length > 0 ? rows : [Row("Man day (inspector)", "2", 300_000, unit: "Day")])
        });

    private static readonly SendQuoteEmailRequest ToClient = new() { SentTo = "buyer@alnoor.com" };

    private static Task<QuoteResponse> Send(Fixture fixture, Guid quote) =>
        fixture.Service.SendAsync(fixture.Request.Id, quote, CoordinatorId, "coordinator", ToClient);

    private static Task<QuoteResponse> Decide(Fixture fixture, Guid quote, QuoteStatus decision, string? note = null) =>
        fixture.Service.RecordDecisionAsync(fixture.Request.Id, quote, CoordinatorId, "coordinator", new QuoteDecisionRequest { Decision = decision, Note = note });

    [Theory, MemberData(nameof(JobStages))]
    public async Task ADraftCanBeWrittenSavedAndSentWhileTheJobRuns(JobStatus stage)
    {
        var (fixture, _, draft) = await WithDraft(stage);
        Assert.Equal("Man day (inspector)", Assert.Single(draft.Table!.Rows).Description);

        await Save(fixture, draft.Id);
        var saved = await Save(fixture, draft.Id, Row("Man day", "3", 300_000), Row("Transport", amount: 50_000));
        Assert.Equal(950_000, saved.AmountPiastres);
        var preview = await fixture.Service.PreviewEmailAsync(fixture.Request.Id, draft.Id, "send", CoordinatorId, "coordinator", ToClient);
        Assert.Empty(preview.Blockers);
        Assert.DoesNotContain(preview.Warnings!, warning => warning.Contains("man day"));

        var sent = await Send(fixture, draft.Id);

        Assert.NotNull(sent.SentAt);
        Assert.Equal(1, sent.Version);
        Assert.StartsWith($"Quotation {Number}", Assert.Single(fixture.Sender.Sent).Subject);
        Assert.Equal(stage, fixture.Request.Status);
    }

    [Theory, MemberData(nameof(JobStages))]
    public async Task AcceptingMakesTheInvoiceAndTakesThePlaceholdersPlace(JobStatus stage)
    {
        var (fixture, placeholder, draft) = await WithDraft(stage);
        await Save(fixture, draft.Id);
        await Send(fixture, draft.Id);
        Assert.Equal(placeholder.Id, Assert.Single(await Queue(fixture)).Id);

        await Decide(fixture, draft.Id, QuoteStatus.Accepted);

        Assert.Equal(600_000, Assert.Single(fixture.Invoices.Items).AmountPiastres);
        Assert.Equal(draft.Id, Assert.Single(await Queue(fixture)).Id);
        Assert.Equal(stage, fixture.Request.Status);
    }

    private static Task<IReadOnlyList<QuoteSummaryResponse>> Queue(Fixture fixture) =>
        fixture.Service.ListQueueAsync(CoordinatorId, "coordinator", null, new QuotationQueueQuery());

    [Theory, MemberData(nameof(JobStages))]
    public async Task AcceptingADraftDirectlyWorksToo(JobStatus stage)
    {
        var (fixture, placeholder, draft) = await WithDraft(stage);
        await Save(fixture, draft.Id);
        Assert.Empty((await fixture.Service.PreviewEmailAsync(fixture.Request.Id, draft.Id, "accept", CoordinatorId, "coordinator", ToClient)).Blockers);

        var accepted = await fixture.Service.AcceptAsync(fixture.Request.Id, draft.Id, CoordinatorId, "coordinator", ToClient);

        Assert.Equal(QuoteStatus.Accepted, accepted.Status);
        Assert.Single(fixture.Invoices.Items);
        Assert.False(placeholder.IsCurrent);
        Assert.Equal(stage, fixture.Request.Status);
    }

    [Theory, MemberData(nameof(JobStages))]
    public async Task ARefusedQuotationLeavesTheJobAndAnotherCanBeWritten(JobStatus stage)
    {
        var (fixture, placeholder, first) = await WithDraft(stage);
        await Save(fixture, first.Id);
        await Send(fixture, first.Id);
        await Decide(fixture, first.Id, QuoteStatus.Rejected, "Too expensive.");

        var second = await Open(fixture);

        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(2, second.Version);
        Assert.Equal(600_000, second.AmountPiastres); // the prices are changed, not typed again
        Assert.True(second.CanEdit);
        Assert.True(placeholder.IsCurrent);
        Assert.Empty(fixture.Invoices.Items);
        Assert.Equal(stage, fixture.Request.Status);
    }

    [Theory, MemberData(nameof(JobStages))]
    public async Task AChangeAfterSendingIsARevision(JobStatus stage)
    {
        var (fixture, _, first) = await WithDraft(stage);
        await Save(fixture, first.Id);
        await Send(fixture, first.Id);

        var second = await Open(fixture);
        Assert.Equal(2, second.Version);
        Assert.Equal(600_000, second.AmountPiastres);
        Assert.Equal("INT/700/2027 rev02", second.ProposalNumber);
        Assert.False((await fixture.Quotes.GetByIdAsync(first.Id))!.IsCurrent);

        await Send(fixture, second.Id);
        Assert.StartsWith("Revised Quotation", fixture.Sender.Sent[1].Subject);
        var third = await fixture.Service.ReopenAsync(fixture.Request.Id, second.Id, CoordinatorId, "coordinator");
        Assert.Equal(3, third.Version);
        Assert.False((await fixture.Quotes.GetByIdAsync(second.Id))!.IsCurrent);
        Assert.Equal(stage, fixture.Request.Status);
    }

    [Theory, MemberData(nameof(JobStages))]
    public async Task ARevisionKeepsPricedMachinesSavedByTheEarlierScreen(JobStatus stage)
    {
        var request = InspectionRequest.Create(
            "Al Noor", "Cairo", null, [RequestItem.Create("Forklift Truck", 1)], CoordinatorId, managerId: ManagerId, manDayDays: 2);
        var fixture = new Fixture(request);
        var draft = await Open(fixture);
        await fixture.Service.UpdateAsync(request.Id, draft.Id, CoordinatorId, "coordinator", new UpdateQuoteRequest
        {
            ProposalNumber = Number, ManDayPricePiastres = 300_000,
            Items = [new UpdateQuoteItem { RequestItemId = request.Items.Single().Id, UnitPricePiastres = 120_000 }]
        });
        request.AssignBeforeQuotation(Inspector, DateTimeOffset.UtcNow.AddDays(1), CoordinatorId);
        WorkUntil(request, stage);
        await Send(fixture, draft.Id);

        var second = await Open(fixture);

        Assert.Equal([120_000L, 300_000L], second.Table!.Rows.Select(row => row.UnitPricePiastres));
        Assert.Equal(720_000, second.AmountPiastres);
        Assert.Equal(stage, request.Status);
    }

    [Theory, MemberData(nameof(JobStages))]
    public async Task AnAcceptedManDayGetsNoSecondQuotation(JobStatus stage)
    {
        var (fixture, _, draft) = await WithDraft(stage);
        await Save(fixture, draft.Id);
        await Send(fixture, draft.Id);
        await Decide(fixture, draft.Id, QuoteStatus.Accepted);

        var refused = await Assert.ThrowsAsync<AuthException>(() => Open(fixture));

        Assert.Equal(("already_accepted", 409), (refused.Code, refused.StatusCode));
        Assert.Equal(stage, fixture.Request.Status);
    }

    [Theory, MemberData(nameof(JobStages))]
    public async Task AnEarlierManDayCanGetAQuotation(JobStatus stage)
    {
        var (fixture, placeholder) = await Earlier(stage);
        Assert.Equal(1, placeholder.Version);

        var draft = await Open(fixture);

        Assert.Equal((1, 0), (draft.Version, placeholder.Version));
        Assert.Empty(draft.ProposalNumber);
        Assert.Empty(draft.SuggestedScope!);
        Assert.Equal(stage, fixture.Request.Status);
    }

    [Theory, MemberData(nameof(JobStages))]
    public async Task TheClientsReplyIsShownAndDismissed(JobStatus stage)
    {
        var (fixture, _, draft) = await WithDraft(stage);
        await Save(fixture, draft.Id);
        await Send(fixture, draft.Id);

        fixture.ClientAnswers("Can you do 250?", draft.Id);
        Assert.True(fixture.Request.HasUnreadClientReply);
        var shown = await fixture.Service.GetAsync(fixture.Request.Id, draft.Id, CoordinatorId, "coordinator");
        Assert.Single(shown.ClientReplies!);

        await fixture.Service.DismissClientReplyAsync(fixture.Request.Id, draft.Id, CoordinatorId, "coordinator");
        Assert.False(fixture.Request.HasUnreadClientReply);
        Assert.Equal(stage, fixture.Request.Status);
    }

    [Theory, MemberData(nameof(JobStages))]
    public async Task SavingTheRequestScreenCannotRewriteTheDraft(JobStatus stage)
    {
        var (fixture, _, draft) = await WithDraft(stage);
        await Save(fixture, draft.Id);

        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Service.SaveRequestAndPrepareQuotationAsync(
            fixture.Request.Id, CoordinatorId, "coordinator",
            new UpdateRequestDetailsRequest { ClientName = "Another", Location = "Giza", Items = [new SaveRequestItem { Name = "Crane", Quantity = 1 }] }));

        var after = await fixture.Service.GetAsync(fixture.Request.Id, draft.Id, CoordinatorId, "coordinator");
        Assert.Equal(600_000, after.AmountPiastres);
        Assert.Equal(stage, fixture.Request.Status);
    }

    [Theory, MemberData(nameof(JobStages))]
    public async Task TheEarlierSaveIsRefusedOnAManDay(JobStatus stage)
    {
        var (fixture, _, draft) = await WithDraft(stage);

        var refused = await Assert.ThrowsAsync<AuthException>(() => fixture.Service.UpdateAsync(
            fixture.Request.Id, draft.Id, CoordinatorId, "coordinator", new UpdateQuoteRequest { ProposalNumber = Number, Items = [], ManDayPricePiastres = 5 }));

        Assert.Equal(("pricing_table_required", 409), (refused.Code, refused.StatusCode));
        Assert.Equal(stage, fixture.Request.Status);
    }

    private static Task<QuoteResponse> Close(Fixture fixture, Guid quote) =>
        fixture.Service.CloseAsNotNeededAsync(fixture.Request.Id, quote, CoordinatorId, "coordinator");

    private static Task<IReadOnlyList<QuoteSummaryResponse>> FullList(Fixture fixture, QuoteListQuery? query = null) =>
        fixture.Service.ListVisibleAsync(CoordinatorId, "coordinator", query ?? new QuoteListQuery());

    [Theory, MemberData(nameof(JobStages))]
    public async Task NoQuotationNeededClosesTheDraftAndTheJobGoesOn(JobStatus stage)
    {
        var (fixture, _, draft) = await WithDraft(stage);
        await Save(fixture, draft.Id);

        var closed = await Close(fixture, draft.Id);

        Assert.Equal((QuoteStatus.Rejected, false), (closed.Status, closed.CanEdit));
        Assert.Equal(Quote.NotNeededReason, closed.ClientReply);
        Assert.Empty(fixture.Sender.Sent);
        Assert.Empty(fixture.Invoices.Items);
        Assert.Empty(await FullList(fixture, new QuoteListQuery(Stage: QuoteStage.Draft)));
        Assert.Equal(stage, fixture.Request.Status);

        var again = await Open(fixture);

        Assert.Equal((draft.Id, 1, Number, 600_000L), (again.Id, again.Version, again.ProposalNumber, again.AmountPiastres));
        Assert.Equal((QuoteStatus.Open, true, null), (again.Status, again.CanEdit, again.ClientReply));
        var preview = await fixture.Service.PreviewEmailAsync(fixture.Request.Id, draft.Id, "send", CoordinatorId, "coordinator", ToClient);
        Assert.StartsWith("Quotation", preview.Subject);
        Assert.Equal(stage, fixture.Request.Status);
    }

    [Fact]
    public async Task OnlyTheUnsentDraftOfAManDayCanBeClosedThisWay()
    {
        var (fixture, _, draft) = await WithDraft(JobStatus.InProgress);
        await Save(fixture, draft.Id);
        await Send(fixture, draft.Id);
        var sent = await Assert.ThrowsAsync<AuthException>(() => Close(fixture, draft.Id));

        var machines = new Fixture();
        var other = await Open(machines);
        var standard = await Assert.ThrowsAsync<AuthException>(() => Close(machines, other.Id));

        Assert.All([sent, standard], refused => Assert.Equal(("not_a_man_day_draft", 409), (refused.Code, refused.StatusCode)));
        Assert.True((await machines.Quotes.GetByIdAsync(other.Id))!.IsEditable);
    }

    [Fact]
    public async Task TheFullListShowsAManDayOnce()
    {
        var (fixture, placeholder) = await Earlier(JobStatus.InProgress);
        Assert.Equal(placeholder.Id, Assert.Single(await FullList(fixture)).Id); // an earlier man day is still listed

        var draft = await Open(fixture);

        Assert.Equal(draft.Id, Assert.Single(await FullList(fixture)).Id);
        Assert.Equal(placeholder.Id, Assert.Single(await Queue(fixture)).Id);
        Assert.Equal(placeholder.Id, Assert.Single(await fixture.Service.ListVisibleAsync(Inspector, "inspector", new QuoteListQuery())).Id);
    }

    [Fact]
    public async Task AManDayIsListedOnceAfterARefusalAndANewQuotation()
    {
        var (fixture, _, first) = await WithDraft(JobStatus.InProgress);
        await Save(fixture, first.Id);
        await Send(fixture, first.Id);
        await Decide(fixture, first.Id, QuoteStatus.Rejected, "Too expensive.");
        Assert.Equal(first.Id, Assert.Single(await FullList(fixture)).Id);

        var second = await Open(fixture);

        Assert.Equal(second.Id, Assert.Single(await FullList(fixture)).Id);
        var refused = (await fixture.Quotes.GetByIdAsync(first.Id))!;
        Assert.Equal((QuoteStatus.Rejected, "Too expensive.", false), (refused.Status, refused.ClientReply, refused.IsCurrent)); // what the client said is kept

        await Save(fixture, second.Id);
        await Send(fixture, second.Id);
        await Decide(fixture, second.Id, QuoteStatus.Accepted);
        Assert.Equal(second.Id, Assert.Single(await FullList(fixture)).Id);
        Assert.Single(fixture.Invoices.Items);
    }

    public static TheoryData<JobStatus, bool> WorkDone => new()
    {
        { JobStatus.Assigned, false }, { JobStatus.InProgress, false },
        { JobStatus.CertificateSubmitted, true }, { JobStatus.CertificateReturned, true }, { JobStatus.CertificateApproved, true }, { JobStatus.SentToClient, true }
    };

    [Theory, MemberData(nameof(WorkDone))]
    public async Task TheListMarksAndFindsWorkDoneAndNotSent(JobStatus stage, bool marked)
    {
        var (fixture, _, draft) = await WithDraft(stage == JobStatus.CertificateReturned ? JobStatus.CertificateSubmitted : stage);
        if (stage == JobStatus.CertificateReturned) fixture.Request.TransitionTo(stage, ManagerId);
        await Save(fixture, draft.Id);
        var only = new QuoteListQuery(WorkDoneNotSent: true);

        Assert.Equal(marked, Assert.Single(await FullList(fixture)).WorkDoneNotSent);
        Assert.Equal(marked ? [draft.Id] : [], (await FullList(fixture, only)).Select(row => row.Id));
        Assert.Empty(await fixture.Service.ListVisibleAsync(Guid.NewGuid(), "coordinator", only)); // a colleague's own list

        await Send(fixture, draft.Id);
        Assert.False(Assert.Single(await FullList(fixture)).WorkDoneNotSent);
        Assert.Empty(await FullList(fixture, only));
    }

    [Fact]
    public async Task ADraftIsInNoQueue()
    {
        var (fixture, _, draft) = await WithDraft(JobStatus.InProgress);

        var row = Assert.Single(await FullList(fixture));
        Assert.Equal(draft.Id, row.Id);
        Assert.Null(row.Queue);
        Assert.Null(row.Certificates);

        var queued = Assert.Single(await Queue(fixture));
        Assert.Equal(QuotationQueue.Assigned, queued.Queue);
        Assert.NotNull(queued.Certificates);
    }

    private static readonly AppUser Field = AppUser.Create("field@example.com", "Karim", UserRole.Inspector, managerId: ManagerId);

    private static InspectionRequestService Requests(Fixture fixture) =>
        new(fixture.Requests, new IncomingEmailRequestTests.FakeUserRepository([Coordinator, Field]), quoteRepository: fixture.Quotes);

    [Fact]
    public async Task APricedDraftStaysOpenWhenItsManDayIsAssigned()
    {
        var request = InspectionRequest.Create(
            "Al Noor", "Cairo", null, [RequestItem.Create("Forklift Truck", 1)], CoordinatorId, managerId: ManagerId, manDayDays: 2);
        var fixture = new Fixture(request);
        fixture.Quotes.RequestOf = _ => request;
        var draft = await Open(fixture);
        await Save(fixture, draft.Id);
        Assert.True((await Requests(fixture).GetVisibleAsync(request.Id, CoordinatorId, "coordinator"))!.CanAssignBeforeQuotation);

        var assigned = await Requests(fixture).AssignAsync(
            request.Id, CoordinatorId, "coordinator", Field.Id, DateTimeOffset.UtcNow.AddDays(1), "Gate 3");

        Assert.Equal((JobStatus.Assigned, RequestKind.ManDay, false), (assigned.Status, assigned.Kind, assigned.CanAssignBeforeQuotation));
        var after = await fixture.Service.GetAsync(request.Id, draft.Id, CoordinatorId, "coordinator");
        Assert.Equal((600_000L, true), (after.AmountPiastres, after.CanEdit));
        var queued = Assert.Single(await fixture.Service.ListQueueAsync(CoordinatorId, "coordinator", QuotationQueue.Assigned, new QuotationQueueQuery()));
        Assert.Equal(0, queued.Version);
        var inspectors = Assert.Single(await fixture.Service.ListVisibleAsync(Field.Id, "inspector", new QuoteListQuery()));
        Assert.Null(inspectors.AmountPiastres);
        Assert.NotEqual(draft.Id, inspectors.Id);
    }

    [Fact]
    public async Task AssigningAQuotationDraftWithoutAManDayIsStillRefused()
    {
        var request = InspectionRequest.Create("Al Noor", "Cairo", null, [RequestItem.Create("Forklift Truck", 1)], CoordinatorId, managerId: ManagerId);
        var fixture = new Fixture(request);
        await Open(fixture);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Requests(fixture).AssignAsync(
            request.Id, CoordinatorId, "coordinator", Field.Id, DateTimeOffset.UtcNow.AddDays(1), null));

        Assert.Equal(JobStatus.QuoteDraft, request.Status);
        Assert.Single(await fixture.Quotes.ListForRequestAsync(request.Id));
    }

    [Fact]
    public async Task ATableWithoutAManDayRowIsWarnedAbout()
    {
        var (fixture, _, draft) = await WithDraft(JobStatus.Assigned);
        await Save(fixture, draft.Id, Row("Transport", amount: 50_000));

        var preview = await fixture.Service.PreviewEmailAsync(fixture.Request.Id, draft.Id, "send", CoordinatorId, "coordinator", ToClient);

        Assert.Contains(preview.Warnings!, warning => warning.Contains("man day"));
        Assert.True(preview.CanSend);
    }

    [Fact]
    public async Task ADividedMachineIsOfferedOnce()
    {
        var (fixture, _) = await Earlier(JobStatus.InProgress);
        fixture.Request.AddMachine(RequestItem.Create("Chain Sling grade 4", 12), Inspector);
        fixture.Request.AddMachine(RequestItem.Create("Forklift Truck", 1), Inspector);
        fixture.Request.DivideItem(fixture.Request.Items.First().Id, [(5, "1-5"), (7, "6-12")], Inspector);
        Assert.Equal(3, fixture.Request.Items.Count);

        var draft = await Open(fixture);

        Assert.Equal([("Chain Sling grade 4", 12), ("Forklift Truck", 1)], draft.MachinesToAdd!.Select(machine => (machine.Description, machine.Quantity)).Order());
    }

    [Fact]
    public async Task AGearSplitTheEarlierWayIsOfferedOnceAndNotAfterItsRow()
    {
        var (fixture, _) = await Earlier(JobStatus.InProgress);
        fixture.Request.AddMachine(RequestItem.Create("Chain Sling grade 4", 4), Inspector);
        var sling = fixture.Request.Items.Single();
        fixture.Request.SplitItem(sling.Id, [["1", "2"], ["3", "4"]], "-", Inspector);
        var draft = await Open(fixture);

        var offered = Assert.Single(draft.MachinesToAdd!);
        Assert.Equal(("Chain Sling grade 4", 4), (offered.Description, offered.Quantity));

        var saved = await fixture.Service.UpdateAsync(fixture.Request.Id, draft.Id, CoordinatorId, "coordinator", new UpdateQuoteRequest
        {
            ProposalNumber = "INT/700/2027 rev01", Table = QuotationTableTests.Table(QuotationTableTests.Row("Chain Sling", "4", 10_000, machine: sling.Id))
        });
        Assert.Empty(saved.MachinesToAdd!);
    }
}
