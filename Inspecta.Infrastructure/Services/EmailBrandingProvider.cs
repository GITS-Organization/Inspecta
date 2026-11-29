using Inspecta.Application.Interfaces;
using Inspecta.Infrastructure.Pdf;
using Inspecta.Infrastructure.Pdf.Templates;

namespace Inspecta.Infrastructure.Services;

/// <summary>
/// The company details and logo of the certificate forms, for the signature of the emails: the built-in company's email signature standard
/// (both offices and the row of company values under the signature).
/// </summary>
public sealed class EmailBrandingProvider : IEmailBranding
{
    private static readonly EmailBranding Branding = new(
        DefaultCompanyProfile.Instance.Name,
        "21 Nakib Sharif Ramzy St, Smouha, Alexandria, Egypt",
        DefaultCompanyProfile.Instance.Website,
        PdfAssets.CertificateLogo,
        MoreAddresses: ["522 Hassan Shafiq El-Masry, Al-Narges District, Cairo, Egypt"],
        Taglines:
        [
            new EmailTagline("✓", "Inspection Excellence", "Integrity in Every Inspection."),
            new EmailTagline("♻", "Environmental Sustainability"),
            new EmailTagline("\U0001F310", "Responsible Partnerships")
        ]);

    public EmailBranding Get() => Branding;
}
