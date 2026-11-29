using Inspecta.Application.Interfaces;
using Inspecta.Application.Services;
using Inspecta.Domain.Entities;
using Inspecta.Domain.Enums;

namespace Inspecta.Domain.Tests;

/// <summary>The look of the emails: the text, the signature with the logo, and the email being answered.</summary>
public sealed class EmailLayoutTests
{
    private static readonly EmailBranding Branding = new(
        "Integrity International for Inspection", "21 Nakib Sharif Ramzy st, Smouha, Alexandria, Egypt", "www.integrity-intl.com", [1, 2, 3]);

    private sealed class FixedBranding(EmailBranding branding) : IEmailBranding
    {
        public EmailBranding Get() => branding;
    }

    private static EmailSignatureInfo Signature(string name = "Hager Samy") =>
        new(name, "Business Coordinator", "+20 1035945426", "hager.samy@integrity-intl.com", Branding);

    [Theory]
    [InlineData("<script ")]
    [InlineData("<")]
    [InlineData("<p ")]
    public void AnEmailMadeToChokeTheHtmlCleanupIsAnsweredQuicklyNotAfterMinutesOfWork(string piece)
    {
        // A sender controls this text: thousands of unclosed tags must not turn quoting their email into minutes of CPU.
        var hostile = string.Concat(Enumerable.Repeat(piece, 150_000 / piece.Length));
        var source = RequestEmail.Create(
            Guid.NewGuid(), Guid.NewGuid(), "1", 1, null, hostile, "client@example.com", "Client", "Inspection",
            null, null, null, null, null, null, null, null, null, DateTimeOffset.UtcNow);

        var started = DateTime.UtcNow;
        var quoted = EmailLayout.Quote(source);

        Assert.NotNull(quoted);
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(2), $"took {DateTime.UtcNow - started}");
    }

    [Fact]
    public void TheSignatureHasTheNameTitleContactsAddressWebsiteAndTheLogo()
    {
        var email = EmailLayout.Build("Dears,\ngood day,\n\nRegards,", Signature(), original: null);

        Assert.StartsWith("Dears,", email.Text);
        foreach (var expected in new[]
                 {
                     "Hager Samy", "Business Coordinator", "Integrity International for Inspection", "+20 1035945426", "hager.samy@integrity-intl.com",
                     "21 Nakib Sharif Ramzy st, Smouha, Alexandria, Egypt", "https://www.integrity-intl.com"
                 })
        {
            Assert.Contains(expected, email.Text);
            Assert.Contains(expected, email.Html);
        }

        Assert.Contains("src=\"cid:inspecta-logo\"", email.Html);
        var logo = Assert.Single(email.InlineImages);
        Assert.Equal(("inspecta-logo", "image/png"), (logo.FileName, logo.ContentType));
        Assert.Equal(new byte[] { 1, 2, 3 }, logo.Content);
    }

    [Fact]
    public void APreviewPointsTheLogoAtTheWebAddressInsteadOfCarryingIt()
    {
        var email = EmailLayout.Build("Text", Signature(), null, EmailLayout.PreviewLogoPath);

        Assert.Empty(email.InlineImages);
        Assert.Contains($"src=\"{EmailLayout.PreviewLogoPath}\"", email.Html);
    }

    [Fact]
    public void TheEmailBeingAnsweredIsQuotedBelowTheSignature()
    {
        var original = new QuotedEmail(
            "Buyer <buyer@alnoor.com>", new DateTimeOffset(2026, 10, 27, 13, 33, 0, TimeSpan.Zero), "Hager <hager@integrity-intl.com>", "Rewan <rewan@integrity-intl.com>",
            "Certificates Format", "Please send the format.");

        var email = EmailLayout.Build("Regards,", Signature(), original);

        Assert.True(email.Text.IndexOf("Hager Samy", StringComparison.Ordinal) < email.Text.IndexOf("From: Buyer <buyer@alnoor.com>", StringComparison.Ordinal));
        Assert.Contains("Subject: Certificates Format", email.Text);
        Assert.Contains("Cc: Rewan <rewan@integrity-intl.com>", email.Text);
        Assert.Contains("Tuesday, 27 October 2026 at", email.Text);
        Assert.Contains("Please send the format.", email.Text);
        Assert.Contains("<b>Subject:</b> Certificates Format", email.Html);
        Assert.Contains("Buyer &lt;buyer@alnoor.com&gt;", email.Html);
    }

    [Fact]
    public void ALongOriginalIsShortenedAndNothingIsQuotedWhenThereIsNoOriginal()
    {
        var long8000 = new string('x', 8000);
        var email = EmailLayout.Build("Regards,", Signature(), new QuotedEmail("a@b.com", null, null, null, "S", long8000));

        Assert.InRange(email.Text.Length, 3000, 4000);
        Assert.EndsWith("..." + Environment.NewLine, email.Text);
        Assert.DoesNotContain("From:", EmailLayout.Build("Regards,", Signature(), null).Text);
    }

    [Fact]
    public void TextFromAPersonCannotInjectHtml()
    {
        var email = EmailLayout.Build("<script>alert(1)</script>", Signature("<img src=x onerror=alert(1)>"), new QuotedEmail("<b>x</b>", null, null, null, "<i>s</i>", "<u>t</u>"));

        Assert.DoesNotContain("<script>", email.Html);
        Assert.DoesNotContain("<img src=x", email.Html);
        Assert.DoesNotContain("<u>t</u>", email.Html);
        Assert.Contains("&lt;script&gt;", email.Html);
    }

    [Fact]
    public void TheEmailFollowsTheCompanyStandardWithTheLogoBesideTheDetailsBothOfficesAndTheValuesRow()
    {
        var branding = Branding with
        {
            MoreAddresses = ["522 Hassan Shafiq El-Masry, Al-Narges District, Cairo, Egypt"],
            Taglines = [new EmailTagline("✓", "Inspection Excellence", "Integrity in Every Inspection."), new EmailTagline("♻", "Environmental Sustainability")]
        };
        var email = EmailLayout.Build("Dears,", Signature() with { Branding = branding }, original: null);

        // Times New Roman, 13 pt, black for the whole email; no closing line is made up for the coordinator.
        Assert.StartsWith("<div style=\"font-family:'Times New Roman',Times,serif;font-size:13pt;color:#000000", email.Html);
        Assert.DoesNotContain("With Appreciation", email.Html);
        Assert.DoesNotContain("With Appreciation", email.Text);
        // The logo sits in its own cell, left of the line that separates it from the person.
        Assert.True(email.Html.IndexOf("cid:inspecta-logo", StringComparison.Ordinal) < email.Html.IndexOf("border-left:1.5px solid", StringComparison.Ordinal));
        // In the details cell: the name, then the job title, then the company (the logo's alt text comes earlier and is not counted).
        var details = email.Html[email.Html.IndexOf("border-left:1.5px solid", StringComparison.Ordinal)..];
        Assert.True(details.IndexOf("Hager Samy", StringComparison.Ordinal) < details.IndexOf("Business Coordinator", StringComparison.Ordinal));
        Assert.True(details.IndexOf("Business Coordinator", StringComparison.Ordinal) < details.IndexOf("Integrity International for Inspection", StringComparison.Ordinal));
        foreach (var expected in new[] { "522 Hassan Shafiq El-Masry, Al-Narges District, Cairo, Egypt", "Inspection Excellence", "Integrity in Every Inspection.", "Environmental Sustainability" })
        {
            Assert.Contains(expected, email.Html);
            Assert.Contains(expected, email.Text);
        }

        Assert.Contains(">integrity-intl.com</a>", email.Html);
    }

    [Fact]
    public void ACompanyWithoutValuesOrMoreOfficesPrintsNeither()
    {
        var email = EmailLayout.Build("Dears,", Signature(), original: null);

        Assert.DoesNotContain("Inspection Excellence", email.Html);
        Assert.DoesNotContain("padding-left:1.45em", email.Html);
    }

    [Fact]
    public void ACoordinatorSignsWithTheTitleOfTheirRoleAndWithoutBrandingNothingIsAdded()
    {
        var coordinator = AppUser.Create("hager@integrity-intl.com", "Hager Samy", UserRole.Coordinator);

        var signed = EmailLayout.ForCoordinator("Regards,", coordinator, "hager@integrity-intl.com", null, new FixedBranding(Branding));
        var plain = EmailLayout.ForCoordinator("Regards,", coordinator, "hager@integrity-intl.com", null, null);

        Assert.Contains("Business Coordinator", signed.Text);
        Assert.Equal("Regards,", plain.Text);
        Assert.Empty(plain.InlineImages);
        Assert.Equal("Technical Manager", EmailLayout.JobTitleOf(UserRole.TechnicalManager));
    }

    [Fact]
    public void ACoordinatorWhoSetAJobTitleSignsTheEmailWithItLikeTheQuotationPdf()
    {
        var coordinator = AppUser.Create("hager@integrity-intl.com", "Hager Samy", UserRole.Coordinator);
        coordinator.SetSignatureDetails("Senior Coordinator", null);

        var signed = EmailLayout.ForCoordinator("Regards,", coordinator, "hager@integrity-intl.com", null, new FixedBranding(Branding));

        Assert.Contains("Senior Coordinator", signed.Text);
        Assert.DoesNotContain("Business Coordinator", signed.Text);

        // Cleared again: the title of the role is printed as before.
        coordinator.SetSignatureDetails("", null);
        Assert.Contains("Business Coordinator", EmailLayout.ForCoordinator("Regards,", coordinator, "hager@integrity-intl.com", null, new FixedBranding(Branding)).Text);
    }
}
