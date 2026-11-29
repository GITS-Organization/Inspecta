using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Inspecta.Application.Interfaces;
using Inspecta.Application.Pdf.Models;
using Inspecta.Domain.Entities;
using Inspecta.Domain.Enums;

namespace Inspecta.Application.Services;

/// <summary>Who signs the email.</summary>
public sealed record EmailSignatureInfo(string Name, string? JobTitle, string? Phone, string Email, EmailBranding Branding);

/// <summary>The email being answered, shown below the reply the way a mail program quotes it.</summary>
public sealed record QuotedEmail(string? From, DateTimeOffset? At, string? To, string? Cc, string? Subject, string? Text);

/// <summary>An email as it goes out: plain text, HTML and the images the HTML shows.</summary>
public sealed record LaidOutEmail(string Text, string Html, IReadOnlyList<EmailAttachment> InlineImages);

/// <summary>
/// The look of the emails Inspecta sends, in the company's email standard (Times New Roman, 13 pt, black): the coordinator's text, then the
/// signature (the company logo beside the name, job title, company, phone, email, addresses and website, then the company's values), then the
/// email being answered. The coordinator edits only the text; the rest is added when the email goes out.
/// </summary>
public static class EmailLayout
{
    public const string LogoContentId = "inspecta-logo";
    private const int MaxQuotedLength = 3000;
    private const string Font = "font-family:'Times New Roman',Times,serif;font-size:13pt;color:#000000";

    /// <summary>The job title printed under the name, from the person's role.</summary>
    public static string? JobTitleOf(UserRole role) => role switch
    {
        UserRole.Coordinator => "Business Coordinator",
        UserRole.TechnicalManager => "Technical Manager",
        UserRole.GeneralManager => "General Manager",
        UserRole.FinancialManager => "Financial Manager",
        _ => null
    };

    /// <param name="logoSource">
    /// What the logo's <c>src</c> is: <c>cid:...</c> in an email that carries the logo, or a web address for a preview on screen.
    /// </param>
    /// <param name="appendix">An extra block after the text and before the signature (the table of machines of a renewal reminder). Left out, nothing changes.</param>
    public static LaidOutEmail Build(
        string bodyText, EmailSignatureInfo? signature, QuotedEmail? original, string? logoSource = null, (string Text, string Html)? appendix = null)
    {
        var text = new StringBuilder(bodyText.TrimEnd());
        // A signed email is written in the company's standard font; one without a signature stays exactly as it always was.
        var html = new StringBuilder(signature is null ? string.Empty : $"<div style=\"{Font};line-height:1.4\">");
        html.Append(CertificateDeliveryService.PlainTextToHtml(bodyText.TrimEnd()));
        var images = new List<EmailAttachment>();
        if (appendix is { } block)
        {
            text.Append(Environment.NewLine).Append(Environment.NewLine).Append(block.Text);
            html.Append(block.Html);
        }

        if (signature is not null)
        {
            var branding = signature.Branding;
            var hasLogo = branding.LogoPng is { Length: > 0 };
            var source = logoSource ?? "cid:" + LogoContentId;
            if (hasLogo && logoSource is null)
                images.Add(new EmailAttachment(LogoContentId, branding.LogoPng!, "image/png"));
            text.Append(Environment.NewLine).Append(Environment.NewLine).Append(SignatureText(signature));
            html.Append(SignatureHtml(signature, hasLogo ? source : null));
        }

        if (original is not null)
        {
            text.Append(Environment.NewLine).Append(Environment.NewLine).Append(QuotedText(original));
            html.Append(QuotedHtml(original));
        }

        if (signature is not null) html.Append("</div>");
        return new LaidOutEmail(text.ToString() + Environment.NewLine, html.ToString(), images);
    }

    /// <summary>
    /// The email of a coordinator as it goes out. Without branding (not configured) the text stays as it is, with no signature and
    /// nothing quoted.
    /// </summary>
    public static LaidOutEmail ForCoordinator(
        string bodyText, AppUser? coordinator, string? fromAddress, RequestEmail? source, IEmailBranding? branding, string? logoSource = null,
        (string Text, string Html)? appendix = null)
    {
        if (branding is null || coordinator is null || string.IsNullOrWhiteSpace(fromAddress))
            return appendix is { } block
                ? new LaidOutEmail(bodyText + Environment.NewLine + Environment.NewLine + block.Text, CertificateDeliveryService.PlainTextToHtml(bodyText) + block.Html, [])
                : new LaidOutEmail(bodyText, CertificateDeliveryService.PlainTextToHtml(bodyText), []);
        // The title the person set themselves (also printed on their quotations), else the title of their role.
        var signature = new EmailSignatureInfo(
            coordinator.FullName, string.IsNullOrWhiteSpace(coordinator.JobTitle) ? JobTitleOf(coordinator.Role) : coordinator.JobTitle, coordinator.Phone, fromAddress, branding.Get());
        return Build(bodyText, signature, Quote(source), logoSource, appendix);
    }

    /// <summary>The address the logo is served from for a preview on screen (a real email carries it inside).</summary>
    public const string PreviewLogoPath = "/api/v1/branding/logo.png";

    /// <summary>The company of the team signs the email; a team without a company profile uses the built-in one.</summary>
    public static IEmailBranding? BrandingFor(CompanyBranding? company, IEmailBranding? builtIn)
    {
        if (company is null) return builtIn;

        // A profile that keeps the built-in details only changes the logo; otherwise it is the company's own details.
        if (company.UsesBuiltInDetails)
            return builtIn is null ? null : new FixedBranding(builtIn.Get() with { LogoPng = company.LogoPng ?? builtIn.Get().LogoPng });
        // Its own details; without a logo of its own, the built-in one only for a company that keeps the built-in identity.
        return new FixedBranding(new EmailBranding(company.Name, company.Address, company.Website,
            company.LogoPng ?? (company.KeepsBuiltInIdentity ? builtIn?.Get().LogoPng : null)));
    }

    /// <summary>The logo of the team's company as a preview on screen loads it.</summary>
    public static string PreviewLogoFor(Guid? managerId, CompanyBranding? company) =>
        company?.LogoPng is { Length: > 0 } && managerId is Guid id ? $"/api/v1/branding/{id}/logo.png" : PreviewLogoPath;

    private sealed class FixedBranding(EmailBranding value) : IEmailBranding
    {
        public EmailBranding Get() => value;
    }

    /// <summary>The email a reply answers: sender, date, recipients, subject and the beginning of its text.</summary>
    public static QuotedEmail? Quote(RequestEmail? source)
    {
        if (source is null) return null;
        string Names(IEnumerable<EmailAddressInfo> addresses) =>
            string.Join("; ", addresses.Select(address => string.IsNullOrWhiteSpace(address.Name) ? address.Address : $"{address.Name} <{address.Address}>"));
        var from = string.IsNullOrWhiteSpace(source.FromAddress)
            ? source.FromName
            : string.IsNullOrWhiteSpace(source.FromName) ? source.FromAddress : $"{source.FromName} <{source.FromAddress}>";
        var body = !string.IsNullOrWhiteSpace(source.TextBody) ? source.TextBody : PlainFromHtml(source.HtmlBody);
        return new QuotedEmail(from, source.SentAt ?? source.ReceivedAt, Names(source.GetToAddresses()), Names(source.GetCcAddresses()), source.Subject, body);
    }

    private static string SignatureText(EmailSignatureInfo signature)
    {
        var branding = signature.Branding;
        var lines = new List<string> { signature.Name };
        if (!string.IsNullOrWhiteSpace(signature.JobTitle)) lines.Add(signature.JobTitle);
        lines.Add(branding.CompanyName);
        if (!string.IsNullOrWhiteSpace(signature.Phone)) lines.Add("Tel: " + signature.Phone);
        lines.Add("Email: " + signature.Email);
        lines.AddRange(AddressesOf(branding));
        if (!string.IsNullOrWhiteSpace(branding.Website)) lines.Add(WebAddress(branding.Website));
        if (branding.Taglines is { Count: > 0 } taglines)
        {
            lines.Add(string.Empty);
            lines.Add(string.Join(" | ", taglines.Select(tagline => tagline.Title)));
            lines.AddRange(taglines.Where(tagline => !string.IsNullOrWhiteSpace(tagline.Motto)).Select(tagline => tagline.Motto!));
        }

        return string.Join(Environment.NewLine, lines);
    }

    // The company's email standard: the logo on the left, a vertical line, then the person and the company on the right, all in Times New
    // Roman, black; the company's values in a row underneath. Tables and inline styles only, the way mail programs draw them.
    private static string SignatureHtml(EmailSignatureInfo signature, string? logoSource)
    {
        string Encode(string value) => WebUtility.HtmlEncode(value);
        var branding = signature.Branding;
        var html = new StringBuilder();
        html.Append($"<table cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"margin-top:22px;border-collapse:collapse;{Font}\"><tr>");
        if (logoSource is not null)
            html.Append("<td style=\"padding:0 18px 0 0;vertical-align:middle;text-align:center\">")
                .Append($"<img src=\"{Encode(logoSource)}\" alt=\"{Encode(branding.CompanyName)}\" width=\"170\" style=\"display:block;border:0\"></td>");
        html.Append($"<td style=\"{(logoSource is null ? string.Empty : "border-left:1.5px solid #000000;padding:0 0 0 18px;")}vertical-align:top;{Font};line-height:1.35\">");
        html.Append($"<div style=\"font-size:16pt;font-weight:bold\">{Encode(signature.Name)}</div>");
        if (!string.IsNullOrWhiteSpace(signature.JobTitle))
            html.Append($"<div style=\"font-weight:bold\">{Encode(signature.JobTitle)}</div>");
        html.Append($"<div style=\"font-weight:bold;font-size:12pt\">{Encode(branding.CompanyName)}</div>");
        html.Append("<div style=\"margin-top:10px\">");
        if (!string.IsNullOrWhiteSpace(signature.Phone))
            html.Append($"<div>&#128222; <a href=\"tel:{Encode(Regex.Replace(signature.Phone, @"[^\d+]", string.Empty))}\" style=\"color:#000000;text-decoration:none\">{Encode(signature.Phone)}</a></div>");
        html.Append($"<div>&#9993; <a href=\"mailto:{Encode(signature.Email)}\" style=\"color:#000000;text-decoration:none\">{Encode(signature.Email)}</a></div>");
        var first = true;
        foreach (var address in AddressesOf(branding))
        {
            html.Append(first ? $"<div>&#127970; {Encode(address)}</div>" : $"<div style=\"padding-left:1.45em\">{Encode(address)}</div>");
            first = false;
        }

        if (!string.IsNullOrWhiteSpace(branding.Website))
            html.Append($"<div>&#127760; <a href=\"{Encode(WebAddress(branding.Website))}\" style=\"color:#1155CC\">{Encode(ShownWebAddress(branding.Website))}</a></div>");
        html.Append("</div></td></tr></table>");

        if (branding.Taglines is { Count: > 0 } taglines)
        {
            html.Append("<table cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"margin-top:14px;border-collapse:collapse;font-family:'Segoe UI',Arial,sans-serif;font-size:10pt;color:#333333\"><tr>");
            foreach (var tagline in taglines)
            {
                html.Append($"<td style=\"padding:0 36px 0 0;vertical-align:top\"><div><span style=\"color:#2E7D32\">{Encode(tagline.Symbol)}</span> {Encode(tagline.Title)}</div>");
                if (!string.IsNullOrWhiteSpace(tagline.Motto))
                    html.Append($"<div style=\"margin-top:6px;font-weight:bold;font-style:italic\">{Encode(tagline.Motto)}</div>");
                html.Append("</td>");
            }

            html.Append("</tr></table>");
        }

        return html.ToString();
    }

    private static IEnumerable<string> AddressesOf(EmailBranding branding) =>
        new[] { branding.Address }.Concat(branding.MoreAddresses ?? []).Where(address => !string.IsNullOrWhiteSpace(address)).Select(address => address.Trim());

    // "https://www.integrity-intl.com" is shown as "integrity-intl.com"; the link keeps the full address.
    private static string ShownWebAddress(string website) =>
        Regex.Replace(website.Trim(), @"^(https?://)?(www\.)?", string.Empty, RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(100)).TrimEnd('/');

    private static string QuotedText(QuotedEmail original)
    {
        var lines = new List<string> { "________________________________" };
        if (!string.IsNullOrWhiteSpace(original.From)) lines.Add("From: " + original.From);
        if (original.At is { } at) lines.Add("Date: " + Format(at));
        if (!string.IsNullOrWhiteSpace(original.To)) lines.Add("To: " + original.To);
        if (!string.IsNullOrWhiteSpace(original.Cc)) lines.Add("Cc: " + original.Cc);
        if (!string.IsNullOrWhiteSpace(original.Subject)) lines.Add("Subject: " + original.Subject);
        if (Shorten(original.Text) is { Length: > 0 } text)
        {
            lines.Add(string.Empty);
            lines.Add(text);
        }

        return string.Join(Environment.NewLine, lines);
    }

    private static string QuotedHtml(QuotedEmail original)
    {
        string Encode(string value) => WebUtility.HtmlEncode(value);
        var html = new StringBuilder();
        html.Append("<div style=\"margin-top:20px;border-top:1px solid #b5b5b5;padding-top:10px;font-family:'Segoe UI',Arial,sans-serif;font-size:14px;line-height:1.5;color:#222\">");
        void Line(string label, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value)) html.Append($"<div><b>{label}:</b> {Encode(value)}</div>");
        }

        Line("From", original.From);
        Line("Date", original.At is { } at ? Format(at) : null);
        Line("To", original.To);
        Line("Cc", original.Cc);
        Line("Subject", original.Subject);
        if (Shorten(original.Text) is { Length: > 0 } text)
            html.Append($"<div style=\"margin-top:10px;color:#555;white-space:pre-wrap\">{Encode(text)}</div>");
        html.Append("</div>");
        return html.ToString();
    }

    // Tuesday, 27 October 2026 at 4:33 PM (Cairo time when the server knows it).
    private static string Format(DateTimeOffset at)
    {
        foreach (var id in new[] { "Africa/Cairo", "Egypt Standard Time" })
        {
            try
            {
                at = TimeZoneInfo.ConvertTime(at, TimeZoneInfo.FindSystemTimeZoneById(id));
                break;
            }
            catch (Exception exception) when (exception is TimeZoneNotFoundException or InvalidTimeZoneException)
            {
            }
        }

        return at.ToString("dddd, d MMMM yyyy 'at' h:mm tt", CultureInfo.InvariantCulture);
    }

    private static string Shorten(string? text)
    {
        var clean = (text ?? string.Empty).Replace("\r\n", "\n").Trim();
        clean = Regex.Replace(clean, @"\n{3,}", "\n\n");
        return clean.Length > MaxQuotedLength ? clean[..MaxQuotedLength].TrimEnd() + "..." : clean;
    }

    // The HTML of an incoming email is written by a stranger: a few thousand unclosed tags make these patterns do work that grows with the
    // square of the length. So the text read is capped, every pattern has a time limit, and when a limit is hit the quote is simply left out.
    private const int MaxHtmlRead = 100_000;
    private static readonly TimeSpan HtmlTimeLimit = TimeSpan.FromMilliseconds(250);
    private static readonly Regex HtmlBreaks = new(@"<(br|/p|/div|/tr|/li)[^>]*>", RegexOptions.IgnoreCase, HtmlTimeLimit);
    private static readonly Regex HtmlScripts = new(@"<(script|style)[\s\S]*?</\1>", RegexOptions.IgnoreCase, HtmlTimeLimit);
    private static readonly Regex HtmlTags = new("<[^>]+>", RegexOptions.None, HtmlTimeLimit);
    private static readonly Regex HtmlSpaces = new(@"[ \t]+", RegexOptions.None, HtmlTimeLimit);

    private static string PlainFromHtml(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return string.Empty;
        try
        {
            var read = html.Length > MaxHtmlRead ? html[..MaxHtmlRead] : html;
            var withBreaks = HtmlBreaks.Replace(read, "\n");
            var stripped = HtmlScripts.Replace(withBreaks, string.Empty);
            stripped = HtmlTags.Replace(stripped, string.Empty);
            return HtmlSpaces.Replace(WebUtility.HtmlDecode(stripped), " ");
        }
        catch (RegexMatchTimeoutException)
        {
            return string.Empty;
        }
    }

    private static string WebAddress(string website) =>
        website.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? website.Trim() : "https://" + website.Trim();
}
