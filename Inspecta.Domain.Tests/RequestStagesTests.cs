using Inspecta.Application.Contracts.Requests;
using Inspecta.Application.Services;
using Inspecta.Domain.Enums;

namespace Inspecta.Domain.Tests;

/// <summary>How long each stage of a request took, worked out from its status history (calendar time).</summary>
public sealed class RequestStagesTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 2, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Actor = Guid.NewGuid();

    private static RequestHistoryResponse At(JobStatus? from, JobStatus to, int minutes, string? note = null) =>
        new(from, to, Actor, Start.AddMinutes(minutes), note);

    private static RequestStageResult Stages(DateTimeOffset now, params RequestHistoryResponse[] history) =>
        RequestStages.Calculate(history, now);

    private static TimelineStage Of(RequestStageResult result, string key) => result.Stages.Single(stage => stage.Key == key);

    [Fact]
    public void TheNormalPathGivesEveryStageItsDuration()
    {
        var result = Stages(Start.AddDays(10),
            At(null, JobStatus.RequestReceived, 0),
            At(JobStatus.RequestReceived, JobStatus.QuoteDraft, 30),
            At(JobStatus.QuoteDraft, JobStatus.QuoteSent, 90),
            At(JobStatus.QuoteSent, JobStatus.Unassigned, 90 + 1440),
            At(JobStatus.Unassigned, JobStatus.Assigned, 1530 + 60),
            At(JobStatus.Assigned, JobStatus.TaskAccepted, 1590 + 10),
            At(JobStatus.TaskAccepted, JobStatus.InProgress, 1600 + 30),
            At(JobStatus.InProgress, JobStatus.CertificateSubmitted, 1630 + 240),
            At(JobStatus.CertificateSubmitted, JobStatus.CertificateApproved, 1870 + 120),
            At(JobStatus.CertificateApproved, JobStatus.SentToClient, 1990 + 45));

        Assert.Equal(90 * 60, Of(result, "quoting").Seconds);
        Assert.Equal(1440 * 60, Of(result, "client_decision").Seconds);
        Assert.Equal(60 * 60, Of(result, "scheduling").Seconds);
        Assert.Equal(40 * 60, Of(result, "waiting_to_start").Seconds);
        Assert.Equal(240 * 60, Of(result, "inspection").Seconds);
        Assert.Equal(120 * 60, Of(result, "review").Seconds);
        Assert.Equal(45 * 60, Of(result, "delivery").Seconds);
        Assert.All(result.Stages, stage => Assert.False(stage.InProgress));
        Assert.Equal(Start, result.StartedAt);
        Assert.Equal(Start.AddMinutes(2035), result.FinishedAt);
        Assert.Equal(new[] { "quoting", "client_decision", "scheduling", "waiting_to_start", "inspection", "review", "delivery" },
            result.Stages.Select(stage => stage.Key));
    }

    [Fact]
    public void TheQuotingStageEndsWhenAManDayIsAssignedBeforeItsOffer()
    {
        var result = Stages(Start.AddMinutes(300),
            At(null, JobStatus.RequestReceived, 0),
            At(JobStatus.RequestReceived, JobStatus.QuoteDraft, 30),
            At(JobStatus.QuoteDraft, JobStatus.Assigned, 100));

        Assert.Equal(100 * 60, Of(result, "quoting").Seconds);
        Assert.False(Of(result, "quoting").InProgress);
        Assert.Null(Of(result, "client_decision").Seconds);
        Assert.True(Of(result, "waiting_to_start").InProgress);
        Assert.Equal(200 * 60, Of(result, "waiting_to_start").Seconds);
    }

    [Fact]
    public void CounterOffersExtendTheClientDecisionAndAreCounted()
    {
        var result = Stages(Start.AddDays(10),
            At(null, JobStatus.RequestReceived, 0),
            At(JobStatus.RequestReceived, JobStatus.QuoteDraft, 10),
            At(JobStatus.QuoteDraft, JobStatus.QuoteSent, 100),
            At(JobStatus.QuoteSent, JobStatus.ClientCountered, 200),
            At(JobStatus.ClientCountered, JobStatus.QuoteDraft, 210),
            At(JobStatus.QuoteDraft, JobStatus.CounterOfferSent, 230),
            At(JobStatus.CounterOfferSent, JobStatus.ClientCountered, 300),
            At(JobStatus.ClientCountered, JobStatus.QuoteDraft, 310),
            At(JobStatus.QuoteDraft, JobStatus.CounterOfferSent, 320),
            At(JobStatus.CounterOfferSent, JobStatus.Unassigned, 500));

        var decision = Of(result, "client_decision");

        Assert.Equal(Start.AddMinutes(100), decision.From);
        Assert.Equal(Start.AddMinutes(500), decision.To);
        Assert.Equal(400 * 60, decision.Seconds);
        Assert.Equal(2, decision.Repeats);
        Assert.Equal(100 * 60, Of(result, "quoting").Seconds);
    }

    [Fact]
    public void AReturnedCertificateExtendsTheReviewAndIsCounted()
    {
        var result = Stages(Start.AddDays(10),
            At(null, JobStatus.RequestReceived, 0),
            At(JobStatus.RequestReceived, JobStatus.Assigned, 5),
            At(JobStatus.Assigned, JobStatus.TaskAccepted, 10),
            At(JobStatus.TaskAccepted, JobStatus.InProgress, 20),
            At(JobStatus.InProgress, JobStatus.CertificateSubmitted, 500),
            At(JobStatus.CertificateSubmitted, JobStatus.CertificateReturned, 600, "Fix the serial number"),
            At(JobStatus.CertificateReturned, JobStatus.InProgress, 650),
            At(JobStatus.InProgress, JobStatus.CertificateSubmitted, 800),
            At(JobStatus.CertificateSubmitted, JobStatus.CertificateApproved, 900));

        var inspection = Of(result, "inspection");
        var review = Of(result, "review");

        Assert.Equal(480 * 60, inspection.Seconds);
        Assert.Equal(0, inspection.Repeats);
        Assert.Equal(Start.AddMinutes(500), review.From);
        Assert.Equal(Start.AddMinutes(900), review.To);
        Assert.Equal(400 * 60, review.Seconds);
        Assert.Equal(1, review.Repeats);
    }

    [Fact]
    public void AJobAssignedWithoutAQuotationHasNoQuotingAndNoClientDecision()
    {
        var result = Stages(Start.AddDays(10),
            At(null, JobStatus.RequestReceived, 0),
            At(JobStatus.RequestReceived, JobStatus.Assigned, 5));

        foreach (var key in new[] { "quoting", "client_decision" })
        {
            var stage = Of(result, key);
            Assert.Null(stage.From);
            Assert.Null(stage.To);
            Assert.Null(stage.Seconds);
            Assert.False(stage.InProgress);
        }

        Assert.Equal(Start, Of(result, "scheduling").From);
        Assert.Equal(5 * 60, Of(result, "scheduling").Seconds);
    }

    [Fact]
    public void ARunningStageHasNoEndAndCountsUntilNow()
    {
        var now = Start.AddMinutes(1000);
        var result = Stages(now,
            At(null, JobStatus.RequestReceived, 0),
            At(JobStatus.RequestReceived, JobStatus.Assigned, 5),
            At(JobStatus.Assigned, JobStatus.TaskAccepted, 10),
            At(JobStatus.TaskAccepted, JobStatus.InProgress, 20));

        var inspection = Of(result, "inspection");

        Assert.True(inspection.InProgress);
        Assert.Null(inspection.To);
        Assert.Equal(980 * 60, inspection.Seconds);
        Assert.Null(Of(result, "review").From);
        Assert.False(Of(result, "review").InProgress);
        Assert.Null(result.FinishedAt);
    }

    [Theory]
    [InlineData(JobStatus.QuoteRejected)]
    [InlineData(JobStatus.ClientDeclined)]
    public void ARequestTurnedDownEndsEarlyAndTheLaterStagesStayEmpty(JobStatus end)
    {
        var result = Stages(Start.AddDays(10),
            At(null, JobStatus.RequestReceived, 0),
            At(JobStatus.RequestReceived, JobStatus.QuoteDraft, 10),
            At(JobStatus.QuoteDraft, JobStatus.QuoteSent, 20),
            At(JobStatus.QuoteSent, end, 50, "Too expensive"));

        var decision = Of(result, "client_decision");

        Assert.Equal(Start.AddMinutes(50), decision.To);
        Assert.Equal(30 * 60, decision.Seconds);
        Assert.False(decision.InProgress);
        Assert.Equal(Start.AddMinutes(50), result.FinishedAt);
        Assert.Null(Of(result, "scheduling").From);
    }

    [Fact]
    public void AnEditOfTheRequestDoesNotChangeTheStages()
    {
        var plain = Stages(Start.AddDays(10),
            At(null, JobStatus.RequestReceived, 0),
            At(JobStatus.RequestReceived, JobStatus.QuoteDraft, 30),
            At(JobStatus.QuoteDraft, JobStatus.QuoteSent, 90));
        var edited = Stages(Start.AddDays(10),
            At(null, JobStatus.RequestReceived, 0),
            At(JobStatus.RequestReceived, JobStatus.RequestReceived, 5, "Machine added: Crane"),
            At(JobStatus.RequestReceived, JobStatus.QuoteDraft, 30),
            At(JobStatus.QuoteDraft, JobStatus.QuoteDraft, 40, "Machine changed: Crane"),
            At(JobStatus.QuoteDraft, JobStatus.QuoteSent, 90));

        Assert.Equal(plain.Stages, edited.Stages);
    }

    [Fact]
    public void AQuotationStillBeingPreparedIsTheRunningStageAndNothingThrows()
    {
        var result = Stages(Start.AddMinutes(100),
            At(null, JobStatus.RequestReceived, 0),
            At(JobStatus.RequestReceived, JobStatus.QuoteDraft, 10));

        var quoting = Of(result, "quoting");

        Assert.True(quoting.InProgress);
        Assert.Null(quoting.To);
        Assert.Equal(100 * 60, quoting.Seconds);
        Assert.Null(Of(result, "client_decision").From);
    }

    [Fact]
    public void ARequestOnlyReceivedIsWaitingForItsQuotationNotForAnInspector()
    {
        var result = Stages(Start.AddMinutes(50), At(null, JobStatus.RequestReceived, 0));

        Assert.True(Of(result, "quoting").InProgress);
        Assert.Equal(50 * 60, Of(result, "quoting").Seconds);
        Assert.Null(Of(result, "scheduling").From);
        Assert.Single(result.Stages, stage => stage.InProgress);
    }

    [Fact]
    public void ADirectCertificateSkipsQuotingAndSchedulingCompletely()
    {
        var result = Stages(Start.AddDays(1),
            At(null, JobStatus.RequestReceived, 0),
            At(JobStatus.RequestReceived, JobStatus.InProgress, 5));

        Assert.All(new[] { "quoting", "client_decision", "scheduling", "waiting_to_start" }, key =>
        {
            Assert.Null(Of(result, key).From);
            Assert.Null(Of(result, key).Seconds);
        });
        Assert.True(Of(result, "inspection").InProgress);
    }

    [Fact]
    public void ARequestTurnedDownAtIntakeEndsInQuotingWithNothingElse()
    {
        var result = Stages(Start.AddDays(1),
            At(null, JobStatus.RequestReceived, 0),
            At(JobStatus.RequestReceived, JobStatus.QuoteRejected, 20, "Not needed"));

        Assert.Equal(20 * 60, Of(result, "quoting").Seconds);
        Assert.Null(Of(result, "scheduling").From);
        Assert.Equal(Start.AddMinutes(20), result.FinishedAt);
        Assert.DoesNotContain(result.Stages, stage => stage.InProgress);
    }

    [Fact]
    public void DismissingTheClientsReplyIsNotAnotherOffer()
    {
        var result = Stages(Start.AddDays(1),
            At(null, JobStatus.RequestReceived, 0),
            At(JobStatus.RequestReceived, JobStatus.QuoteDraft, 5),
            At(JobStatus.QuoteDraft, JobStatus.QuoteSent, 10),
            At(JobStatus.QuoteSent, JobStatus.ClientCountered, 20),
            At(JobStatus.ClientCountered, JobStatus.QuoteSent, 30, "The client's reply was dismissed."));

        Assert.Equal(0, Of(result, "client_decision").Repeats);
    }

    [Fact]
    public void AnEmptyHistoryGivesNoStagesAndNoStart()
    {
        var result = Stages(Start);

        Assert.Null(result.StartedAt);
        Assert.Null(result.FinishedAt);
        Assert.All(result.Stages, stage => Assert.Null(stage.Seconds));
    }
}
