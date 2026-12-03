namespace Inspecta.Domain.Entities;

/// <summary>
/// A signature as a user registered it: drawn strokes, or an uploaded picture kept by its hash (see <see cref="SignatureImage"/>),
/// never both. A certificate keeps its own copy of this reference, so what it was signed with does not change afterwards.
/// </summary>
public sealed record HandSignature(string? StrokesJson, string? ImageHash)
{
    /// <summary>The signature made of these stored values, or null when there is none ("[]" is the stored form of no strokes).</summary>
    public static HandSignature? Of(string? strokesJson, string? imageHash) =>
        !string.IsNullOrWhiteSpace(imageHash) ? new HandSignature(null, imageHash)
        : string.IsNullOrWhiteSpace(strokesJson) || strokesJson == "[]" ? null
        : new HandSignature(strokesJson, null);
}
