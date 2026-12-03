using System.Globalization;
using Inspecta.Application.Pdf.Models;
using Inspecta.Infrastructure.Services;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Inspecta.Infrastructure.Pdf.Templates;

/// <summary>
/// The Report of Thorough Examination of one machine, laid out like the company's Word forms; an unsatisfactory examination is
/// printed as its red "Defect Report". One layout serves every machine: the item table and the checklist come from the machine's
/// template, the rest (client, dates, questionnaire, notes, signatures and QR code) is the same for all. The QR is printed from the
/// inspector's first submit, so the technical manager previews it too; the DRAFT mark stays until the certificate is approved.
/// This file holds the page: identity of the company, header, footer and the building blocks.
/// </summary>
public sealed partial class CertificatePdfTemplate : QuestPdfTemplate<CertificatePdfModel>
{
    // The colours of the forms.
    private static readonly Color Navy = Color.FromHex("#3B5B8C");
    private static readonly Color Red = Color.FromHex("#EE0000");
    private static readonly Color Green = Color.FromHex("#4E8F5A");
    private static readonly Color LinkGreen = Color.FromHex("#196B24");
    private static readonly Color LabelFill = Color.FromHex("#DCE6F1");
    private static readonly Color ValueFill = Color.FromHex("#F6F8FB");
    private static readonly Color HeaderText = Color.FromHex("#555555");
    private static readonly Color FailedFill = Color.FromHex("#FBE3E1");
    private static readonly Color Ink = Colors.Black;

    private const float TextSize = 8;
    private const float Gridline = 0.6f;
    private const string DefaultCertificateTitle = "Report of Thorough Examination";
    private const string DefectTitle = "Defect Report of Thorough Examination";

    // The built-in identity: used by a company that keeps it and has no company details of its own.
    private const string BuiltInName = "INTEGRITY INTERNATIONAL FOR INSPECTION";
    private const string BuiltInTagline = "Industrial & Energy Inspection Services";
    private const string BuiltInAddress = "21 Nakib Sharif Ramzy St., Smouha, Alexandria, Egypt";
    private const string BuiltInPhones = "+20 01034462363 | +20 01035945426 | +20 01099983254";
    private static readonly string[] BuiltInEmails = ["Ibrahim.ashraf@integrity-intl.com", "Hager.Samy@integrity-intl.com"];
    private const string BuiltInCopyrightHolder = "Integrity International Inspection";
    private const string BuiltInIssuer = "Integrity International for Inspection";
    private const string BuiltInSigner = "Ahmed Khalil";

    private static readonly QrCodeRenderer QrCodes = new();

    public override string FileName(CertificatePdfModel model) =>
        $"certificate-{SafeFileName(model.CertificateNumber ?? model.ItemName)}.pdf";

    protected override string Title(CertificatePdfModel model) =>
        $"{ReportTitle(model)} {model.CertificateNumber ?? "(draft)"} - {model.ItemName}";

    protected override void ComposeDocument(IDocumentContainer document, CertificatePdfModel model) =>
        document.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.MarginHorizontal(35);
            page.MarginTop(31);
            page.MarginBottom(29);
            page.DefaultTextStyle(style => style
                .FontFamily(PdfFonts.CertificateFamily, PdfFonts.ArabicFamily)
                .FontSize(TextSize)
                .FontColor(Ink));
            // The double frame of the forms on every page.
            page.Background().Padding(24).Border(0.8f).BorderColor(Ink).Padding(1.4f).Border(0.8f).BorderColor(Ink);
            page.Header().Element(container => ComposeHeader(container, model));
            page.Content().PaddingVertical(2).Element(container => ComposeBody(container, model));
            page.Footer().Element(container => ComposeFooter(container, model));
            if (model.IsDraft)
                page.Foreground().AlignCenter().AlignMiddle().Rotate(-35)
                    .Text("DRAFT").FontSize(110).Bold().FontColor(Color.FromRGB(190, 197, 210).WithAlpha(90));
        });

    // ---- Identity -----------------------------------------------------------------------------------------------

    // The company details of the profile; none when the team has no profile or keeps the built-in details.
    private static CompanyBranding? Details(CertificatePdfModel model) => model.Company is { UsesBuiltInDetails: false } ? model.Company : null;

    // A company that has not set its own logo or accreditation marks gets the built-in ones only if it may use the built-in identity.
    private static bool MayUseBuiltIn(CertificatePdfModel model) => model.Company is null || model.Company.MayUseBuiltInIdentity;

    private static byte[]? Logo(CertificatePdfModel model) => model.Company?.LogoPng ?? (MayUseBuiltIn(model) ? PdfAssets.CertificateLogo : null);

    private static byte[]? Accreditations(CertificatePdfModel model) =>
        model.Company?.AccreditationsPng ?? (MayUseBuiltIn(model) ? PdfAssets.Accreditations : null);

    private static Color Brand(CertificatePdfModel model) => Details(model) is { } company ? Color.FromHex(company.PrimaryColor) : Navy;

    private static Color Accent(CertificatePdfModel model) => Details(model) is { } company ? Color.FromHex(company.AccentColor) : Green;

    // The colour of the title and the section bars: red on a defect report.
    private static Color Main(CertificatePdfModel model) => model.IsDefectReport ? Red : Brand(model);

    private static string ReportTitle(CertificatePdfModel model) => model.IsDefectReport ? DefectTitle : DefaultCertificateTitle;

    // ---- Header and footer (on every page) ----------------------------------------------------------------------

    protected override void ComposeHeader(IContainer container, CertificatePdfModel model) =>
        container.Column(column =>
        {
            column.Item().Row(row =>
            {
                if (Logo(model) is { Length: > 0 } logo)
                    row.ConstantItem(118).AlignMiddle().Height(68).Image(logo).FitArea();
                row.RelativeItem().PaddingLeft(8).Column(lines => ComposeCompany(lines, model));
            });
            // From the second page on, the page still says which certificate it belongs to.
            column.Item().SkipOnce().AlignRight().Text(
                    $"Certificate Number: {model.CertificateNumber ?? "(on approval)"}    Certificate Date: {IssueDate(model)}")
                .Bold().FontSize(7.4f);
            column.Item().PaddingTop(3).PaddingBottom(2).AlignCenter()
                .Text(ReportTitle(model)).Bold().FontSize(13.5f).FontColor(Main(model));
        });

    private static void ComposeCompany(ColumnDescriptor lines, CertificatePdfModel model)
    {
        var company = Details(model);
        lines.Item().Text(company?.CertificateTitle ?? BuiltInName).Bold().FontSize(11).FontColor(Brand(model));
        var tagline = company is null ? BuiltInTagline : company.Tagline;
        if (!string.IsNullOrWhiteSpace(tagline)) lines.Item().Text(tagline).Bold().FontColor(Accent(model));
        var address = company is null ? BuiltInAddress : company.Address;
        if (!string.IsNullOrWhiteSpace(address)) lines.Item().Text(address).FontColor(HeaderText);
        var phones = company is null ? BuiltInPhones : string.Join(" | ", company.Phones);
        if (phones.Length > 0) lines.Item().Text($"Tel: {phones}").Bold().FontColor(HeaderText);
        foreach (var email in HeaderEmails(model))
            lines.Item().Text(text =>
            {
                text.Span("Email: ").FontColor(HeaderText);
                text.Span(email).Underline().FontColor(LinkGreen);
            });
    }

    // The built-in header prints the two addresses of the forms. A company with its own details shows the people of the job, else its own.
    private static IReadOnlyList<string> HeaderEmails(CertificatePdfModel model)
    {
        if (Details(model) is not { } company) return BuiltInEmails;
        var contacts = model.ContactEmails();
        return contacts.Count > 0 ? contacts : company.Emails.Take(2).ToArray();
    }

    protected override void ComposeFooter(IContainer container, CertificatePdfModel model) =>
        container.Column(column =>
        {
            column.Item().Row(row =>
            {
                row.RelativeItem().AlignBottom().Column(left =>
                {
                    left.Item().Background(Brand(model)).PaddingVertical(1.8f).AlignCenter().Text("COPYRIGHT").Bold().FontSize(6.5f).FontColor(Colors.White);
                    var holder = Details(model)?.CertificateTitle ?? BuiltInCopyrightHolder;
                    left.Item().PaddingTop(2).Text(
                            $"© {holder}. This certificate is issued solely for the use of the named client and shall not be reproduced except in full without written permission. Any modification or deletion invalidates this certificate.")
                        .FontSize(6).FontColor(HeaderText).AlignCenter();
                });
                if (Accreditations(model) is { Length: > 0 } accreditations)
                    row.ConstantItem(176).PaddingLeft(10).AlignBottom().AlignRight().Height(36).Image(accreditations).FitArea();
            });
            column.Item().AlignCenter().Text(text =>
            {
                text.DefaultTextStyle(style => style.FontSize(6).FontColor(PdfTheme.Muted));
                text.Span("Page ");
                text.CurrentPageNumber();
                text.Span(" of ");
                text.TotalPages();
            });
        });

    // ---- Building blocks ----------------------------------------------------------------------------------------

    private static IContainer LabelCell(IContainer container) => Filled(container, LabelFill);

    private static IContainer ValueCell(IContainer container) => Filled(container, ValueFill);

    // The white gridlines of the forms; the fill goes behind the padding too.
    private static IContainer Filled(IContainer container, Color fill) =>
        container.Border(Gridline).BorderColor(Colors.White).Background(fill).PaddingVertical(1.6f).PaddingHorizontal(4).AlignMiddle();

    private static void Label(IContainer container, string label) => container.Element(LabelCell).Text(label).Bold();

    private static void Value(IContainer container, string? value) => container.Element(ValueCell).Text(Show(value));

    private static void Bar(ColumnDescriptor column, CertificatePdfModel model, string title) =>
        column.Item().Background(Main(model)).PaddingVertical(1.7f).PaddingHorizontal(4).Text(title).Bold().FontColor(Colors.White);

    private const string TickSvg =
        "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"8\" height=\"8\" viewBox=\"0 0 12 12\"><path d=\"M1.5 6.5 L4.8 10 L10.5 1.8\" fill=\"none\" stroke=\"#000000\" stroke-width=\"2\"/></svg>";

    /// <summary>A box of the form with its words beside it; the chosen one carries a tick.</summary>
    private static void TickBox(IContainer container, bool ticked, string label) =>
        container.Row(row =>
        {
            row.ConstantItem(8).AlignMiddle().Width(8).Height(8).Border(0.7f).BorderColor(Ink).Element(box =>
            {
                if (ticked) box.Svg(TickSvg);
            });
            row.RelativeItem().PaddingLeft(3).AlignMiddle().Text(label).Bold();
        });

    private static string Show(string? value) => string.IsNullOrWhiteSpace(value) ? "—" : value;

    private static string IssueDate(CertificatePdfModel model) => model.CertificateDate is { } issued ? Format(issued) : "(on approval)";

    private static string Format(DateTimeOffset value) => value.UtcDateTime.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static string Format(DateOnly? value) => value?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "—";

    private static string SafeFileName(string value)
    {
        var cleaned = new string(value.Select(character => char.IsLetterOrDigit(character) || character is '-' or '_' ? character : '-').ToArray());
        return cleaned.Trim('-') is { Length: > 0 } name ? name : "certificate";
    }
}
