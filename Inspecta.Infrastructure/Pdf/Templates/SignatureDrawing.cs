using System.Globalization;
using System.Text;
using System.Text.Json;
using Inspecta.Application.Pdf.Models;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace Inspecta.Infrastructure.Pdf.Templates;

/// <summary>
/// A signature in a box of fixed size: the picture the user uploaded, or their drawn strokes. One that cannot be read leaves the box
/// blank, so an old or damaged signature never stops a certificate from being printed.
/// </summary>
public static class SignatureDrawing
{
    public const float Width = 90;
    public const float Height = 28;

    public static void Draw(IContainer container, CertificatePdfSignature signature)
    {
        if (signature.Image is { Length: > 0 } picture)
        {
            if (new PdfImageReader().CanRead(picture)) container.Image(picture).FitArea();
            return;
        }

        if (Svg(signature.StrokesJson) is { } drawing) container.Svg(drawing);
    }

    /// <summary>The strokes (lists of x,y numbers from 0 to 1) as a drawing, or null when there is nothing to draw.</summary>
    private static string? Svg(string? strokesJson)
    {
        if (string.IsNullOrWhiteSpace(strokesJson)) return null;
        try
        {
            using var document = JsonDocument.Parse(strokesJson);
            if (document.RootElement.ValueKind != JsonValueKind.Array) return null;
            var lines = new StringBuilder();
            foreach (var stroke in document.RootElement.EnumerateArray())
            {
                var points = stroke.ValueKind == JsonValueKind.Object && stroke.TryGetProperty("p", out var encoded) ? encoded : stroke;
                if (points.ValueKind != JsonValueKind.Array) continue;
                var numbers = points.EnumerateArray().Where(value => value.ValueKind == JsonValueKind.Number).Select(value => value.GetDouble()).ToArray();
                if (numbers.Length < 4) continue;
                lines.Append("<polyline fill=\"none\" stroke=\"#10246B\" stroke-width=\"1.2\" stroke-linecap=\"round\" stroke-linejoin=\"round\" points=\"");
                for (var index = 0; index + 1 < numbers.Length; index += 2)
                    lines.Append(CultureInfo.InvariantCulture, $"{numbers[index] * Width:0.##},{numbers[index + 1] * Height:0.##} ");
                lines.Append("\"/>");
            }

            return lines.Length == 0
                ? null
                : string.Create(CultureInfo.InvariantCulture,
                    $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{Width}\" height=\"{Height}\" viewBox=\"0 0 {Width} {Height}\">{lines}</svg>");
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
