using Inspecta.Application.Authorization;
using System.IdentityModel.Tokens.Jwt;
using Inspecta.Api.Authorization;
using Inspecta.Application.Contracts.Quotations;
using Inspecta.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Inspecta.Api.Controllers;

/// <summary>The quotations the current user can see, across all requests.</summary>
[ApiController]
[Route("api/v1/quotations")]
public sealed class QuotationsController(IQuoteService quoteService) : ControllerBase
{
    /// <summary>
    /// List quotations, newest activity first. A coordinator sees only the quotations of the requests they own (manual or email; a request moves to a colleague with the transfer);
    /// managers see their team, Admin sees everything. An inspector only gets the accepted
    /// quotations of the jobs assigned to them, without any price.
    /// </summary>
    /// <remarks>
    /// <c>stage</c> is <c>draft</c> (still being prepared), <c>sent</c> (waiting for the client), <c>accepted</c> or
    /// <c>rejected</c>; leave it out for all. Only the latest revision of each request is returned unless
    /// <c>includeSuperseded=true</c>. <c>q</c> searches client, quotation number and location. <c>pageSize</c> defaults
    /// to 50 (max 100). Each row has <c>requestId</c> and <c>id</c>: open it with
    /// <c>GET /requests/{requestId}/quotes/{id}</c> and work on it with <c>PUT</c> there while <c>canEdit</c> is true.
    /// To hand out work: <c>stage=accepted&amp;assigned=false</c> lists the accepted quotations still waiting for an
    /// inspector, and <c>inspectorId=...</c> lists what one inspector has been given. Rows show <c>inspectorName</c> and
    /// <c>scheduledAt</c> once assigned. <c>from</c> and <c>to</c> (<c>yyyy-MM-dd</c>, either or both, both days included, UTC) keep only
    /// the quotations made in that period (<c>createdAt</c>). <c>workDoneNotSent=true</c> lists only the man days whose inspection is finished while
    /// their quotation is still a draft; each row says the same in <c>workDoneNotSent</c>.
    /// </remarks>
    [RequirePermission(Permissions.QuotesListAll)]
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<QuoteSummaryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<QuoteSummaryResponse>>> List(
        [FromQuery] Guid? managerId,
        [FromQuery] string? stage,
        [FromQuery] string? q,
        [FromQuery] Guid? inspectorId,
        [FromQuery] bool? assigned,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] bool includeSuperseded = false,
        [FromQuery] bool workDoneNotSent = false,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = QuoteListQuery.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        var role = User.FindFirst("role")?.Value ?? string.Empty;
        if (!Guid.TryParse(User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var actorId)) return Unauthorized();
        var query = new QuoteListQuery(
            ManagerId: managerId,
            Stage: string.IsNullOrWhiteSpace(stage) ? null : ParseStage(stage),
            Search: q,
            IncludeSuperseded: includeSuperseded,
            Page: page,
            PageSize: pageSize,
            InspectorId: inspectorId,
            Assigned: assigned,
            From: from,
            To: to,
            WorkDoneNotSent: workDoneNotSent);
        return Ok(await quoteService.ListVisibleAsync(actorId, role, query, cancellationToken));
    }

    private static QuoteStage ParseStage(string value) =>
        Enum.TryParse<QuoteStage>(value, ignoreCase: true, out var stage) && Enum.IsDefined(stage)
            ? stage
            : throw new ArgumentException("stage must be 'draft', 'sent', 'accepted' or 'rejected'.");
}
