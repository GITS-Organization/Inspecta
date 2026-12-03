using Inspecta.Application.Authorization;
using System.IdentityModel.Tokens.Jwt;
using Inspecta.Api.Authorization;
using Inspecta.Application.Contracts.Certificates;
using Inspecta.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Inspecta.Api.Controllers;

/// <summary>Read the certificates of a request's items. They are filled, submitted and approved only through the Quotation queue.</summary>
[ApiController]
[ApiExplorerSettings(IgnoreApi = true)] // hidden from Swagger; the endpoints keep working
[Route("api/v1/requests/{requestId:guid}/certificates")]
public sealed class CertificatesController(ICertificateService certificateService) : ControllerBase
{
    /// <summary>List certificates for all items in a request.</summary>
    [RequirePermission(Permissions.CertificatesView)]
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<CertificateResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<CertificateResponse>>> List(Guid requestId, CancellationToken cancellationToken)
    {
        if (!TryGetActor(out var actorId, out var role)) return Unauthorized();
        var certificates = await certificateService.ListAsync(requestId, actorId, role, cancellationToken);
        return certificates is null ? NotFound() : Ok(certificates);
    }

    /// <summary>Get the certificate for one request item.</summary>
    [RequirePermission(Permissions.CertificatesView)]
    [HttpGet("{requestItemId:guid}")]
    [ProducesResponseType<CertificateResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CertificateResponse>> Get(
        Guid requestId,
        Guid requestItemId,
        CancellationToken cancellationToken)
    {
        if (!TryGetActor(out var actorId, out var role)) return Unauthorized();
        var certificate = await certificateService.GetAsync(requestId, requestItemId, actorId, role, cancellationToken);
        return certificate is null ? NotFound() : Ok(certificate);
    }

    private bool TryGetActor(out Guid actorId, out string role)
    {
        role = User.FindFirst("role")?.Value ?? string.Empty;
        return Guid.TryParse(User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out actorId);
    }
}
