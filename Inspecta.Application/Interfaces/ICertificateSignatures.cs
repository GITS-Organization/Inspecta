using Inspecta.Application.Contracts.Auth;
using Inspecta.Domain.Entities;

namespace Inspecta.Application.Interfaces;

/// <summary>The uploaded signature pictures, each kept once under its hash.</summary>
public interface ISignatureImageRepository
{
    /// <summary>Stores the picture unless the same bytes are already stored.</summary>
    Task AddIfMissingAsync(SignatureImage image, CancellationToken cancellationToken = default);

    Task<byte[]?> FindAsync(string hash, CancellationToken cancellationToken = default);
}

/// <summary>Says whether a picture can really be drawn, so a damaged upload is refused instead of breaking a certificate later.</summary>
public interface IImageReader
{
    bool CanRead(byte[] image);
}

/// <summary>The signature each user registers in their profile and that is printed on certificates.</summary>
public interface ICertificateSignatureService
{
    Task<CertificateSignatureResponse> GetAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<CertificateSignatureResponse> SaveAsync(Guid userId, SaveCertificateSignatureRequest request, CancellationToken cancellationToken = default);
}
