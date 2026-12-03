using Inspecta.Application.Contracts.Auth;
using Inspecta.Application.Exceptions;
using Inspecta.Application.Interfaces;
using Inspecta.Domain.Entities;

namespace Inspecta.Application.Services;

public sealed class CertificateSignatureService(
    IUserRepository users, ISignatureImageRepository images, IImageReader imageReader) : ICertificateSignatureService
{
    public async Task<CertificateSignatureResponse> GetAsync(Guid userId, CancellationToken cancellationToken = default) =>
        await ResponseAsync(await UserAsync(userId, cancellationToken), cancellationToken);

    public async Task<CertificateSignatureResponse> SaveAsync(
        Guid userId, SaveCertificateSignatureRequest request, CancellationToken cancellationToken = default)
    {
        var strokes = string.IsNullOrWhiteSpace(request.Strokes) ? null : request.Strokes.Trim();
        var picture = string.IsNullOrWhiteSpace(request.ImageBase64) ? null : request.ImageBase64.Trim();
        if (strokes is not null && picture is not null)
            throw new ArgumentException("Send the drawn strokes or a picture, not both.");

        var user = await UserAsync(userId, cancellationToken);
        if (picture is not null)
        {
            var image = SignatureImage.Create(Decode(picture));
            if (!imageReader.CanRead(image.Content)) throw new ArgumentException("The signature picture cannot be read; upload it again.");
            await images.AddIfMissingAsync(image, cancellationToken);
            user.SetSignatureImage(image.Hash);
        }
        else
        {
            if (strokes is not null) InspectionCertificate.ValidateSignature(strokes);
            user.SetSignature(strokes);
        }

        await users.SaveAsync(user, cancellationToken);
        return await ResponseAsync(user, cancellationToken);
    }

    private async Task<AppUser> UserAsync(Guid userId, CancellationToken cancellationToken) =>
        await users.GetByIdAsync(userId, cancellationToken) ?? throw new AuthException("user_not_found", "User was not found.", 404);

    private async Task<CertificateSignatureResponse> ResponseAsync(AppUser user, CancellationToken cancellationToken)
    {
        var signature = user.CertificateSignature;
        var content = signature?.ImageHash is { } hash ? await images.FindAsync(hash, cancellationToken) : null;
        return new CertificateSignatureResponse(
            signature is not null,
            signature?.StrokesJson,
            content is null ? null : Convert.ToBase64String(content),
            content is null ? null : SignatureImage.ContentType(content));
    }

    private static byte[] Decode(string base64)
    {
        // A browser's file reader gives "data:image/png;base64,....".
        var comma = base64.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ? base64.IndexOf(',') : -1;
        try
        {
            return Convert.FromBase64String(base64[(comma + 1)..]);
        }
        catch (FormatException)
        {
            throw new ArgumentException("The signature picture is not valid base64.");
        }
    }
}
