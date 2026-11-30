using Inspecta.Application.Certificates;
using Inspecta.Application.Contracts.Certificates;
using Inspecta.Application.Interfaces;
using Inspecta.Application.Pdf;

namespace Inspecta.Application.Services;

/// <summary>The certificates filed under a client, and the public check behind a certificate's QR code.</summary>
public sealed class ClientCertificateService(
    IClientRepository clientRepository,
    ICertificateFileRepository certificateFiles,
    IQrCodeRenderer? qrCodes = null,
    ICompanyBrandingProvider? companyBranding = null,
    ICompanyVerificationDomainRepository? verificationDomains = null)
{
    /// <summary>The issuer of a certificate drawn with the built-in identity of the first customer.</summary>
    public const string Issuer = "Integrity International Inspection";

    public async Task<IReadOnlyList<ClientCertificateResponse>> ListAsync(Guid clientId, Guid? actorId = null, string? role = null, CancellationToken cancellationToken = default)
    {
        if (await clientRepository.GetByIdAsync(clientId, tracking: false, cancellationToken) is null)
            throw new KeyNotFoundException("Client was not found.");
        return await MapAsync(certificateFiles, await VisibleAsync(clientId, actorId, role, cancellationToken), cancellationToken);
    }

    /// <summary>One page of the client's archive (newest first) with the total; the rows after the page are never mapped.</summary>
    public async Task<Contracts.PagedList<ClientCertificateResponse>> ListPageAsync(
        Guid clientId, int offset, int limit, Guid? actorId = null, string? role = null, CancellationToken cancellationToken = default)
    {
        if (await clientRepository.GetByIdAsync(clientId, tracking: false, cancellationToken) is null)
            throw new KeyNotFoundException("Client was not found.");
        var all = await VisibleAsync(clientId, actorId, role, cancellationToken);
        var page = all.Skip(offset).Take(limit).ToArray();
        return new Contracts.PagedList<ClientCertificateResponse>(await MapAsync(certificateFiles, page, cancellationToken), all.Count);
    }

    // A coordinator sees only the certificates of the requests they own (the same rule as the client history); managers and the platform owner
    // see the whole client.
    private async Task<IReadOnlyList<IssuedCertificateSummary>> VisibleAsync(Guid clientId, Guid? actorId, string? role, CancellationToken cancellationToken)
    {
        var all = await certificateFiles.ListForClientAsync(clientId, cancellationToken);
        if (role is null || role is "admin" or "technical_manager") return all; // no role: an internal caller (the controller always passes the token's role)
        if (role != "coordinator" || actorId is not Guid coordinatorId) return [];
        var owned = (await clientRepository.GetRequestHistoryAsync(clientId, cancellationToken))
            .Where(request => RequestAccess.IsVisible(request, coordinatorId, role)).Select(request => request.Id).ToHashSet();
        return all.Where(file => owned.Contains(file.RequestId)).ToArray();
    }

    private async Task EnsureVisibleAsync(Guid clientId, Guid fileId, Guid? actorId, string? role, CancellationToken cancellationToken)
    {
        if (role is not (null or "admin" or "technical_manager") && actorId is not null && (await VisibleAsync(clientId, actorId, role, cancellationToken)).All(file => file.Id != fileId))
            throw new KeyNotFoundException("Certificate was not found.");
    }

    /// <summary>The rows of the archive, each with how and when it reached the client (empty until it is handed over).</summary>
    public static async Task<IReadOnlyList<ClientCertificateResponse>> MapAsync(
        ICertificateFileRepository certificateFiles, IReadOnlyList<IssuedCertificateSummary> files, CancellationToken cancellationToken = default)
    {
        var handovers = (await certificateFiles.ListHandoversAsync(files.Select(file => file.CertificateId).ToArray(), cancellationToken))
            .ToDictionary(value => value.CertificateId);
        return files.Select(file => new ClientCertificateResponse(
                file.Id, file.RequestId, file.CertificateNumber, file.ItemName, file.ExaminationDate, file.NextExaminationDate,
                file.IssuedAt, file.FileName, file.Sha256, file.VerificationCode, file.QrData, file.Result.ToInspectionResult(),
                handovers.TryGetValue(file.CertificateId, out var handover)
                    ? new ClientCertificateDelivery(handover.EmailSent, handover.SentTo, handover.Cc, handover.Subject, handover.SentAt)
                    : null))
            .ToArray();
    }

    public async Task<PdfFile> GetPdfAsync(Guid clientId, Guid fileId, Guid? actorId = null, string? role = null, CancellationToken cancellationToken = default)
    {
        await EnsureVisibleAsync(clientId, fileId, actorId, role, cancellationToken);
        var file = await certificateFiles.GetForClientAsync(clientId, fileId, cancellationToken)
            ?? throw new KeyNotFoundException("Certificate was not found.");
        return new PdfFile(file.Content, file.FileName);
    }

    /// <summary>The QR code of an issued certificate (the one printed on it) as a PNG, to send to the client.</summary>
    public async Task<DownloadFile> GetQrCodeAsync(Guid clientId, Guid fileId, Guid? actorId = null, string? role = null, CancellationToken cancellationToken = default)
    {
        await EnsureVisibleAsync(clientId, fileId, actorId, role, cancellationToken);
        var file = await certificateFiles.GetForClientAsync(clientId, fileId, cancellationToken)
            ?? throw new KeyNotFoundException("Certificate was not found.");
        if (string.IsNullOrWhiteSpace(file.QrData) || qrCodes is null)
            throw new KeyNotFoundException("This certificate has no QR code.");
        return new DownloadFile(qrCodes.RenderPng(file.QrData), $"qr-{file.CertificateNumber}.png", "image/png");
    }

    /// <summary>
    /// Checks a code from a QR. <c>valid</c> says the certificate was issued by us; <c>status</c> is <c>valid</c> or, once its
    /// next examination date has passed, <c>expired</c>. Shows only what is printed on the certificate itself.
    /// </summary>
    public async Task<CertificateVerificationResponse> VerifyAsync(string? code, DateOnly today, CancellationToken cancellationToken = default, string? host = null)
    {
        var normalized = Normalize(code);
        if (normalized is null)
            return Unknown();
        var file = await certificateFiles.FindByVerificationCodeAsync(normalized, cancellationToken);
        if (file is null || !await HostMayShowAsync(host, file.ManagerId, cancellationToken)) return Unknown();
        var expired = file.NextExaminationDate is { } next && next < today;
        return new CertificateVerificationResponse(
            true,
            expired ? "expired" : "valid",
            file.CertificateNumber,
            file.ItemName,
            file.ClientName,
            file.ExaminationDate,
            file.NextExaminationDate,
            file.IssuedAt,
            await IssuerOfAsync(file.ManagerId, cancellationToken),
            PdfPath(normalized),
            file.Result.ToInspectionResult());
    }

    /// <summary>The company that issued the certificate, as its certificates name it: its own issuer name, or the built-in one.</summary>
    private async Task<string> IssuerOfAsync(Guid companyId, CancellationToken cancellationToken) =>
        companyBranding is not null && await companyBranding.GetAsync(companyId, cancellationToken) is { MayUseBuiltInIdentity: false } company
            ? company.IssuerName
            : Issuer;

    /// <summary>
    /// The issued PDF behind a QR code, for the public page's download button. Anyone holding the code may download it:
    /// the code is 16 random characters and the route is rate limited.
    /// </summary>
    public async Task<PdfFile?> GetPdfByCodeAsync(string? code, CancellationToken cancellationToken = default, string? host = null)
    {
        var normalized = Normalize(code);
        if (normalized is null) return null;
        var file = await certificateFiles.GetByVerificationCodeAsync(normalized, cancellationToken);
        return file is null || !await HostMayShowAsync(host, file.ManagerId, cancellationToken) ? null : new PdfFile(file.Content, file.FileName);
    }

    /// <summary>
    /// A host that is registered to a company only shows that company's certificates: a code of another company answers like an unknown
    /// one. A host nobody registered (the platform address, localhost, anything else) shows any code, as before. <paramref name="host"/> is
    /// the request host; it is never taken from a forwarded header.
    /// </summary>
    private async Task<bool> HostMayShowAsync(string? host, Guid certificateCompanyId, CancellationToken cancellationToken)
    {
        if (verificationDomains is null || VerificationHost.Normalize(host) is not { } normalized) return true;
        return await verificationDomains.FindCompanyIdByHostAsync(normalized, cancellationToken) is not { } owner || owner == certificateCompanyId;
    }

    /// <summary>Where the public page downloads the certificate from.</summary>
    public static string PdfPath(string code) => $"/verify/{Uri.EscapeDataString(code)}/pdf";

    private static string? Normalize(string? code) =>
        code?.Trim().ToUpperInvariant() is { Length: >= 8 and <= 64 } normalized ? normalized : null;

    private static CertificateVerificationResponse Unknown() =>
        new(false, "not_found", null, null, null, null, null, null, null);
}
