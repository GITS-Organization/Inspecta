using System.Reflection;
using QuestPDF.Drawing;

namespace Inspecta.Infrastructure.Pdf;

/// <summary>
/// Registers the fonts embedded under <c>Pdf/Fonts</c> (any <c>.ttf</c> file). When Inter files are there the documents
/// use Inter, as the reference design does; without them QuestPDF's built-in font (Lato) is used. Certificates use Arimo
/// (the metrics of Arial, which the company's forms are written in). Every document falls back to Noto Sans Arabic, so
/// Arabic names never print as empty boxes.
/// </summary>
public static class PdfFonts
{
    public const string CertificateFamily = "Arimo";
    public const string ArabicFamily = "Noto Sans Arabic";

    private const string PreferredFamily = "Inter";
    private const string FallbackFamily = "Lato";

    public static string Family { get; private set; } = FallbackFamily;

    public static void Register()
    {
        var assembly = typeof(PdfFonts).Assembly;
        var registered = false;
        foreach (var name in assembly.GetManifestResourceNames()
                     .Where(resource => resource.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)))
        {
            using var stream = assembly.GetManifestResourceStream(name);
            if (stream is null) continue;
            FontManager.RegisterFont(stream);
            registered |= name.Contains(PreferredFamily, StringComparison.OrdinalIgnoreCase);
        }

        Family = registered ? PreferredFamily : FallbackFamily;
    }
}
