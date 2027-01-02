using Inspecta.Domain.Entities;
using Inspecta.Domain.Enums;

namespace Inspecta.Domain.Tests;

/// <summary>A man day whose quotation is still being priced: the job goes to an inspector, and the quotation keeps its own state.</summary>
public sealed class ManDayDraftDomainTests
{
    private static readonly Guid Coordinator = Guid.NewGuid();
    private static readonly Guid Inspector = Guid.NewGuid();
    private static readonly DateTimeOffset Visit = DateTimeOffset.UtcNow.AddDays(2);

    private static InspectionRequest Request(int? days, params JobStatus[] path)
    {
        var request = InspectionRequest.Create(
            "Client", "Cairo", null, [RequestItem.Create("Forklift Truck", 1)], Coordinator, managerId: Guid.NewGuid(), manDayDays: days);
        foreach (var status in path) request.TransitionTo(status, Coordinator);
        return request;
    }

    [Fact]
    public void AManDayBeingPricedCanGoToAnInspector()
    {
        var request = Request(2, JobStatus.QuoteDraft);
        var before = request.History.Count;

        Assert.True(request.CanAssignBeforeQuotation);
        Assert.False(request.QuotationIsSeparate);
        request.AssignBeforeQuotation(Inspector, Visit, Coordinator, "  Ask for Ali at the gate. ");

        Assert.Equal(JobStatus.Assigned, request.Status);
        Assert.Equal(RequestKind.ManDay, request.Kind);
        Assert.True(request.QuotationIsSeparate);
        Assert.False(request.CanAssignBeforeQuotation);
        Assert.Equal(Inspector, request.InspectorId);
        Assert.Equal(Visit, request.ScheduledAt);
        Assert.Equal("Ask for Ali at the gate.", request.AssignmentNote);
        Assert.Equal(2, request.ManDayDays);
        var entry = Assert.Single(request.History.Skip(before));
        Assert.Equal((JobStatus.QuoteDraft, JobStatus.Assigned), (entry.FromStatus, entry.ToStatus));
    }

    public static TheoryData<int?, JobStatus[]> NotBeforeTheQuotation => new()
    {
        { null, [JobStatus.QuoteDraft] },
        { 2, [] },
        { 2, [JobStatus.QuoteDraft, JobStatus.QuoteSent] }
    };

    [Theory, MemberData(nameof(NotBeforeTheQuotation))]
    public void AnyOtherRequestCannotGoBeforeItsQuotation(int? days, JobStatus[] path)
    {
        var request = Request(days, path);
        var (status, entries) = (request.Status, request.History.Count);

        Assert.False(request.CanAssignBeforeQuotation);
        Assert.Throws<InvalidOperationException>(() => request.AssignBeforeQuotation(Inspector, Visit, Coordinator));

        Assert.Equal((status, entries), (request.Status, request.History.Count));
        Assert.Equal(RequestKind.Standard, request.Kind);
        Assert.Null(request.InspectorId);
    }

    [Fact]
    public void OnlyAPlaceholderStandsBesideOrGivesWay()
    {
        var requestId = Guid.NewGuid();
        var placeholder = Quote.CreateAccepted(requestId, Coordinator, "MD");
        var real = Quote.Create(requestId, 1, 0, DateTimeOffset.UtcNow.AddDays(14), Coordinator, requestNumber: "INT-1");
        real.SetDraftDetails([QuoteItem.ManDay(1, 100_000)], null, null);

        Assert.Throws<InvalidOperationException>(real.StandBeside);
        Assert.Throws<InvalidOperationException>(() => real.GiveWayTo(placeholder));
        Assert.Throws<InvalidOperationException>(() => placeholder.GiveWayTo(real)); // not accepted yet
        Assert.Equal(1, real.Version);

        placeholder.StandBeside();
        Assert.Equal(0, placeholder.Version);
        Assert.True(placeholder.IsCurrent);

        real.Send();
        real.RecordClientDecision(QuoteStatus.Accepted);
        placeholder.GiveWayTo(real);
        Assert.False(placeholder.IsCurrent);
    }
}
