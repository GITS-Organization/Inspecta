using System.ComponentModel.DataAnnotations;

namespace Inspecta.Application.Contracts.Auth;

/// <summary>
/// The signature a user puts on certificates: send <c>strokes</c> (drawn on the screen) or <c>imageBase64</c> (an uploaded picture),
/// not both. Sending neither removes the signature.
/// </summary>
public sealed record SaveCertificateSignatureRequest
{
    /// <summary>A JSON array of strokes, each a list of x,y numbers between 0 and 1, for example <c>[[0.1,0.2,0.3,0.4]]</c>.</summary>
    [MaxLength(100_000)]
    public string? Strokes { get; init; }

    /// <summary>A PNG or JPEG of at most 300 KB, as base64 (a <c>data:image/...;base64,</c> prefix is accepted).</summary>
    [MaxLength(450_000)]
    public string? ImageBase64 { get; init; }
}

/// <summary>The saved signature; <c>strokes</c> or <c>imageBase64</c> (with <c>imageContentType</c>), or neither.</summary>
public sealed record CertificateSignatureResponse(bool HasSignature, string? Strokes, string? ImageBase64, string? ImageContentType);
