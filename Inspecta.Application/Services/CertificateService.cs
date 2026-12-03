using Inspecta.Application.Contracts.Certificates;
using Inspecta.Application.Interfaces;
using Inspecta.Domain.Entities;

namespace Inspecta.Application.Services;

public sealed class CertificateService(
    ICertificateRepository certificateRepository,
    IRequestRepository requestRepository) : ICertificateService
{
    public async Task<IReadOnlyList<CertificateResponse>?> ListAsync(
        Guid requestId,
        Guid actorId,
        string role,
        CancellationToken cancellationToken = default)
    {
        var request = await requestRepository.GetByIdAsync(requestId, tracking: false, cancellationToken);
        if (request is null || !CanAccess(request, actorId, role)) return null;
        return (await certificateRepository.ListForRequestAsync(requestId, cancellationToken))
            .Select(CertificateResponseMapper.Map)
            .ToArray();
    }

    public async Task<CertificateResponse?> GetAsync(
        Guid requestId,
        Guid requestItemId,
        Guid actorId,
        string role,
        CancellationToken cancellationToken = default)
    {
        var request = await requestRepository.GetByIdAsync(requestId, tracking: false, cancellationToken);
        if (request is null || !CanAccess(request, actorId, role)) return null;
        EnsureRequestItemExists(request, requestItemId);
        var certificate = await certificateRepository.GetByRequestItemIdAsync(
            requestId, requestItemId, tracking: false, cancellationToken);
        return certificate is null ? null : CertificateResponseMapper.Map(certificate);
    }

    private static RequestItem EnsureRequestItemExists(InspectionRequest request, Guid requestItemId) =>
        request.Items.SingleOrDefault(item => item.Id == requestItemId)
        ?? throw new KeyNotFoundException("Request item was not found.");

    private static bool CanAccess(InspectionRequest request, Guid actorId, string role) =>
        role is "admin" or "technical_manager" ||
        (role == "coordinator" && RequestAccess.IsVisible(request, actorId, role)) ||
        (role == "inspector" && request.InspectorId == actorId);
}
