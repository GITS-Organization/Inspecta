using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Inspecta.Domain.Entities;

/// <summary>
/// An uploaded signature picture, kept once under the SHA-256 of its bytes and never changed: users and certificates refer to it by
/// that hash, so a list of certificates never loads the pictures and replacing a signature leaves older certificates as they were.
/// </summary>
public sealed class SignatureImage
{
    public const int MaxBytes = 300 * 1024;
    public const int MaxSide = 4000;

    private SignatureImage() { }

    public string Hash { get; private set; } = string.Empty;
    public byte[] Content { get; private set; } = [];
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;

    /// <summary>Accepts a PNG or JPEG picture of at most 300 KB and 4000 pixels a side.</summary>
    public static SignatureImage Create(byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.Length > MaxBytes) throw new ArgumentException("The signature picture is larger than 300 KB.");
        var size = SizeOf(content) ?? throw new ArgumentException("The signature picture must be a PNG or JPEG image.");
        if (size.Width < 1 || size.Height < 1 || size.Width > MaxSide || size.Height > MaxSide)
            throw new ArgumentException($"The signature picture must be at most {MaxSide} pixels wide and high.");
        return new SignatureImage { Hash = Convert.ToHexStringLower(SHA256.HashData(content)), Content = content };
    }

    /// <summary><c>image/png</c> or <c>image/jpeg</c>.</summary>
    public static string ContentType(byte[] content) => IsPng(content) ? "image/png" : "image/jpeg";

    private static bool IsPng(ReadOnlySpan<byte> bytes) => bytes.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);

    // The pixel size from the picture's own header, read before anything decodes it.
    internal static (int Width, int Height)? SizeOf(ReadOnlySpan<byte> bytes)
    {
        if (IsPng(bytes))
            return bytes.Length < 24 ? null : (BinaryPrimitives.ReadInt32BigEndian(bytes[16..]), BinaryPrimitives.ReadInt32BigEndian(bytes[20..]));
        if (bytes.Length < 4 || bytes[0] != 0xFF || bytes[1] != 0xD8) return null;
        // JPEG: walk the segments to the "start of frame", which holds the height and the width.
        for (var at = 2; at + 9 < bytes.Length && bytes[at] == 0xFF;)
        {
            var marker = bytes[at + 1];
            if (marker == 0xFF) { at++; continue; }
            if (marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
                return (BinaryPrimitives.ReadUInt16BigEndian(bytes[(at + 7)..]), BinaryPrimitives.ReadUInt16BigEndian(bytes[(at + 5)..]));
            at += 2 + BinaryPrimitives.ReadUInt16BigEndian(bytes[(at + 2)..]);
        }

        return null;
    }
}
