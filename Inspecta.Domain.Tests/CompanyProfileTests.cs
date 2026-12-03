using Inspecta.Application.Contracts.Company;
using Inspecta.Application.Interfaces;
using Inspecta.Application.Pdf;
using Inspecta.Application.Pdf.Models;
using Inspecta.Application.Services;
using Inspecta.Domain.Entities;
using Inspecta.Domain.Enums;
using Inspecta.Infrastructure.Data;
using Inspecta.Infrastructure.Pdf;
using Inspecta.Infrastructure.Repositories;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Inspecta.Domain.Tests;

/// <summary>The identity of a company: what is stored, who may change it, and that the PDFs and emails carry it.</summary>
public sealed class CompanyProfileTests : IDisposable
{
    // A 1 x 1 PNG.
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");

    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private readonly DbContextOptions<InspectaDbContext> options;
    private readonly AppUser manager = AppUser.Create("manager@acme.com", "Acme Manager", UserRole.TechnicalManager);
    private readonly AppUser coordinator = AppUser.Create("coordinator@acme.com", "Acme Coordinator", UserRole.Coordinator);

    public CompanyProfileTests()
    {
        connection.Open();
        options = new DbContextOptionsBuilder<InspectaDbContext>().UseSqlite(connection).Options;
        using var db = Context();
        db.Database.EnsureCreated();
        db.AddRange(manager, coordinator);
        var acme = Company.Create("Acme", id: manager.Id);
        // These tests are about a company that existed before new companies stopped getting the first customer's identity.
        acme.KeepBuiltInIdentity();
        db.Companies.Add(acme);
        db.SaveChanges();
    }

    /// <summary>A company created now, with its technical manager (the company id is the manager's id, as for every company so far).</summary>
    private Guid NewCompany(string name, bool keepsBuiltInIdentity = false)
    {
        using var db = Context();
        var technicalManager = AppUser.Create($"tm{Guid.NewGuid():N}@example.com", "Technical Manager", UserRole.TechnicalManager);
        db.Add(technicalManager);
        var company = Company.Create(name, id: technicalManager.Id);
        if (keepsBuiltInIdentity) company.KeepBuiltInIdentity();
        db.Companies.Add(company);
        db.SaveChanges();
        return technicalManager.Id;
    }

    private static CompanyProfileService Profiles(InspectaDbContext db) =>
        new(new EfCompanyProfileRepository(db), new EfUserRepository(db), new EfCompanyRepository(db));

    [Fact]
    public async Task ANewCompanyWithoutAProfileIsNamedAfterItselfAndNeverAfterTheFirstCustomer()
    {
        var nour = NewCompany("Nour Inspection");
        await using var db = Context();

        var branding = await ((ICompanyBrandingProvider)Profiles(db)).GetAsync(nour);

        Assert.NotNull(branding);
        Assert.False(branding!.UsesBuiltInDetails);
        Assert.Equal("Nour Inspection", branding.Name);
        Assert.Equal("Nour Inspection", branding.CertificateTitle);
        Assert.Equal("Nour Inspection", branding.IssuerName);
        Assert.Empty(branding.Phones);
        Assert.Empty(branding.Emails);
        Assert.Equal(string.Empty, branding.SignerName);
        Assert.Null(branding.LogoPng);
        Assert.Null(branding.AccreditationsPng);
        Assert.NotNull(branding.ToQuotationProfile());
    }

    [Fact]
    public async Task AnImagesOnlyProfileOfANewCompanyKeepsItsImagesUnderItsOwnName()
    {
        var nour = NewCompany("Nour Inspection");
        await using var db = Context();
        var service = Profiles(db);
        await service.SaveAsync(nour, new SaveCompanyProfileRequest { LogoBase64 = Convert.ToBase64String(Png), PrimaryColor = "#112233" });

        var branding = (await ((ICompanyBrandingProvider)service).GetAsync(nour))!;

        Assert.False(branding.UsesBuiltInDetails);
        Assert.Equal("Nour Inspection", branding.IssuerName);
        Assert.Equal(Png, branding.LogoPng);
        Assert.Equal("#112233", branding.PrimaryColor);
    }

    [Fact]
    public async Task ACompanyThatKeepsTheBuiltInIdentityIsDrawnExactlyAsBefore()
    {
        var integrity = NewCompany("Integrity", keepsBuiltInIdentity: true);
        await using var db = Context();
        var service = Profiles(db);

        Assert.Null(await ((ICompanyBrandingProvider)service).GetAsync(integrity));
        await service.SaveAsync(integrity, new SaveCompanyProfileRequest { LogoBase64 = Convert.ToBase64String(Png) });
        Assert.True((await ((ICompanyBrandingProvider)service).GetAsync(integrity))!.UsesBuiltInDetails);
    }

    [Fact]
    public async Task ACompanyThatKeepsTheBuiltInIdentityAndHasItsOwnDetailsAlsoStaysExactlyAsBefore()
    {
        var integrity = NewCompany("Integrity", keepsBuiltInIdentity: true);
        await using (var seed = Context())
        {
            seed.IssuedCertificateFiles.Add(IssuedCertificateFile.Create(Guid.NewGuid(), Guid.NewGuid(), integrity, null, "Client B", "Crane",
                "CERT-2026-0003", "JJJJKKKKLLLLMMMM", new DateOnly(2026, 11, 1), new DateOnly(2027, 11, 1), "c.pdf", [1]));
            seed.SaveChanges();
        }
        await using var db = Context();
        var service = Profiles(db);
        await service.SaveAsync(integrity, Request() with { LogoBase64 = null });

        var branding = (await ((ICompanyBrandingProvider)service).GetAsync(integrity))!;

        Assert.False(branding.UsesBuiltInDetails);
        Assert.True(branding.KeepsBuiltInIdentity);
        // The QR page and the standing notes stay word for word.
        var certificates = new ClientCertificateService(new EfClientRepository(db), new EfCertificateFileRepository(db), null, service);
        Assert.Equal(ClientCertificateService.Issuer, (await certificates.VerifyAsync("jjjjkkkkllllmmmm", new DateOnly(2026, 11, 19))).IssuedBy);
        Assert.Equal(QuotationDefaults.StandardNotes, QuotationDefaults.NotesFor(branding));
        // Without a logo of its own, the built-in logo is still drawn, as before.
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddPdfGeneration(new ConfigurationBuilder().Build());
        using var provider = services.BuildServiceProvider();
        var generator = provider.GetRequiredService<IPdfGenerator>();
        var withoutLogo = generator.Generate(Certificate(branding)).Content.Length;
        var withTinyLogo = generator.Generate(Certificate(branding with { LogoPng = Png })).Content.Length;
        Assert.True(withoutLogo > withTinyLogo, $"{withoutLogo} should be bigger than {withTinyLogo}: the built-in logo is drawn");

        // A new company is told apart by the same flag.
        var nour = NewCompany("Nour Inspection");
        Assert.False((await ((ICompanyBrandingProvider)service).GetAsync(nour))!.KeepsBuiltInIdentity);
    }

    [Fact]
    public async Task TheQrPageNamesTheCompanyThatIssuedTheCertificate()
    {
        var nour = NewCompany("Nour Inspection");
        var integrity = NewCompany("Integrity", keepsBuiltInIdentity: true);
        await using (var seed = Context())
        {
            seed.IssuedCertificateFiles.Add(IssuedCertificateFile.Create(Guid.NewGuid(), Guid.NewGuid(), nour, null, "Client A", "Forklift",
                "CERT-2026-0001", "AAAABBBBCCCCDDDD", new DateOnly(2026, 11, 1), new DateOnly(2027, 11, 1), "a.pdf", [1]));
            seed.IssuedCertificateFiles.Add(IssuedCertificateFile.Create(Guid.NewGuid(), Guid.NewGuid(), integrity, null, "Client B", "Crane",
                "CERT-2026-0002", "EEEEFFFFGGGGHHHH", new DateOnly(2026, 11, 1), new DateOnly(2027, 11, 1), "b.pdf", [1]));
            seed.SaveChanges();
        }

        // The public page has no team.
        await using var db = Context();
        var certificates = new ClientCertificateService(new EfClientRepository(db), new EfCertificateFileRepository(db), null, Profiles(db));
        var today = new DateOnly(2026, 11, 19);

        Assert.Equal("Nour Inspection", (await certificates.VerifyAsync("aaaabbbbccccdddd", today)).IssuedBy);
        Assert.Equal("Integrity International Inspection", (await certificates.VerifyAsync("eeeeffffgggghhhh", today)).IssuedBy);

        var controller = new Inspecta.Api.Controllers.VerificationController(certificates)
        {
            ControllerContext = new Microsoft.AspNetCore.Mvc.ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        var page = (await controller.Page("aaaabbbbccccdddd", CancellationToken.None)).Content!;
        Assert.Contains("Nour Inspection", page);
        Assert.DoesNotContain("Integrity", page);
        var notFound = (await controller.Page("0000000000000000", CancellationToken.None)).Content!;
        Assert.DoesNotContain("Integrity", notFound);

        // A company profile of its own names the issuer.
        await Profiles(db).SaveAsync(nour, Request());
        Assert.Equal("Acme Inspection Services", (await certificates.VerifyAsync("aaaabbbbccccdddd", today)).IssuedBy);
    }

    [Fact]
    public void TheStandingQuotationNotesNameTheCompanyThatQuotes()
    {
        var own = new CompanyBranding("Nour Inspection", "Nour Inspection", "Nour Inspection", "", "", [], [], "", "", null, null, "#112233", "#445566");

        var notes = QuotationDefaults.NotesFor(own);

        Assert.DoesNotContain(notes, note => note.Contains("Integrity"));
        Assert.Contains(notes, note => note.Contains("Nour Inspection's General Conditions of Services"));
        Assert.Equal(QuotationDefaults.StandardNotes, QuotationDefaults.NotesFor(null));
        Assert.Equal(QuotationDefaults.StandardNotes, QuotationDefaults.NotesFor(own with { UsesBuiltInDetails = true }));
    }

    private InspectaDbContext Context() => new(options, new CurrentTenant(new HttpContextAccessor()));

    private static SaveCompanyProfileRequest Request() => new()
    {
        Name = "Acme Inspection Co.",
        CertificateTitle = "Acme Inspection",
        IssuerName = "Acme Inspection Services",
        Tagline = "Safety & Quality Services.",
        Address = "5 Industrial Zone, Cairo, Egypt",
        Phones = ["+20 100 111 2222"],
        Emails = ["info@acme.com", "certs@acme.com"],
        Website = "www.acme.com",
        SignerName = "Mona Hassan",
        PrimaryColor = "#6e2896",
        AccentColor = "#F28C28",
        LogoBase64 = Convert.ToBase64String(Png)
    };

    [Fact]
    public async Task AProfileIsSavedChangedAndItsImagesKeptOrRemovedOnRequest()
    {
        await using var db = Context();
        var service = new CompanyProfileService(new EfCompanyProfileRepository(db), new EfUserRepository(db), new EfCompanyRepository(db));
        Assert.Null(await service.GetAsync(manager.Id));

        var saved = await service.SaveAsync(manager.Id, Request());

        Assert.Equal("Acme Inspection Co.", saved.Name);
        Assert.Equal("#6E2896", saved.PrimaryColor);
        Assert.Equal(["info@acme.com", "certs@acme.com"], saved.Emails);
        Assert.True(saved.HasLogo);
        Assert.False(saved.HasAccreditations);
        Assert.Equal($"/api/v1/branding/{manager.Id}/logo.png", saved.LogoUrl);

        // A second save replaces the text and keeps the logo that was left out.
        await using (var again = Context())
        {
            var changed = await new CompanyProfileService(new EfCompanyProfileRepository(again), new EfUserRepository(again))
                .SaveAsync(manager.Id, Request() with { Name = "Acme Group", LogoBase64 = null });
            Assert.Equal("Acme Group", changed.Name);
            Assert.True(changed.HasLogo);
        }

        // An empty text removes it.
        await using (var removing = Context())
        {
            var service2 = new CompanyProfileService(new EfCompanyProfileRepository(removing), new EfUserRepository(removing));
            Assert.False((await service2.SaveAsync(manager.Id, Request() with { LogoBase64 = string.Empty })).HasLogo);
            Assert.Null(await service2.GetLogoAsync(manager.Id));
        }

        await using var check = Context();
        Assert.Single(await check.CompanyProfiles.ToListAsync());
    }

    [Fact]
    public async Task OnlyATechnicalManagerCanHaveOneAndABadImageOrColourSavesNothing()
    {
        await using var db = Context();
        var service = new CompanyProfileService(new EfCompanyProfileRepository(db), new EfUserRepository(db), new EfCompanyRepository(db));

        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.SaveAsync(coordinator.Id, Request()));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.SaveAsync(Guid.NewGuid(), Request()));
        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(manager.Id, Request() with { LogoBase64 = "not base64!" }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(
            manager.Id, Request() with { LogoBase64 = Convert.ToBase64String("%PDF not an image"u8.ToArray()) }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(manager.Id, Request() with { PrimaryColor = "blue" }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(manager.Id, Request() with { Name = " " }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(
            manager.Id, Request() with { Emails = Enumerable.Range(0, 6).Select(index => $"a{index}@acme.com").ToArray() }));

        await using var check = Context();
        Assert.Empty(await check.CompanyProfiles.ToListAsync());
    }

    [Fact]
    public async Task AProfileWithOnlyImagesAndColoursKeepsTheBuiltInCompanyDetails()
    {
        await using var db = Context();
        var service = new CompanyProfileService(new EfCompanyProfileRepository(db), new EfUserRepository(db), new EfCompanyRepository(db));

        var saved = await service.SaveAsync(manager.Id, new SaveCompanyProfileRequest
        {
            LogoBase64 = Convert.ToBase64String(Png), PrimaryColor = "#112233"
        });

        Assert.True(saved.UsesBuiltInDetails);
        Assert.True(saved.HasLogo);
        Assert.Equal(string.Empty, saved.Name);
        var branding = (await ((ICompanyBrandingProvider)service).GetAsync(manager.Id))!;
        Assert.True(branding.UsesBuiltInDetails);
        Assert.Null(branding.ToQuotationProfile());
        Assert.Equal("#112233", branding.PrimaryColor);

        // The email signature keeps the built-in company and only takes the new logo.
        var builtIn = new FixedBranding(new EmailBranding("Integrity", "Alexandria", "www.integrity-intl.com", [9]));
        var signature = EmailLayout.BrandingFor(branding, builtIn)!.Get();
        Assert.Equal("Integrity", signature.CompanyName);
        Assert.Equal(Png, signature.LogoPng);
        Assert.Equal([9], EmailLayout.BrandingFor(branding with { LogoPng = null }, builtIn)!.Get().LogoPng);

        // Giving the details later replaces them, and a name without an address is refused.
        var detailed = await service.SaveAsync(manager.Id, Request() with { LogoBase64 = null });
        Assert.False(detailed.UsesBuiltInDetails);
        Assert.True(detailed.HasLogo);
        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(manager.Id, new SaveCompanyProfileRequest { Name = "Only a name" }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(manager.Id, new SaveCompanyProfileRequest { Address = "Only an address" }));
    }

    [Fact]
    public async Task ATeamWithAProfileGetsItsBrandingAndATeamWithoutOneGetsNone()
    {
        await using var db = Context();
        var service = new CompanyProfileService(new EfCompanyProfileRepository(db), new EfUserRepository(db), new EfCompanyRepository(db));
        await service.SaveAsync(manager.Id, Request());

        var branding = await ((ICompanyBrandingProvider)service).GetAsync(manager.Id);
        Assert.Equal("Acme Inspection Services", branding!.IssuerName);
        Assert.Equal("Acme Inspection", branding.CertificateTitle);
        Assert.Equal("Mona Hassan", branding.SignerName);
        Assert.Equal("info@acme.com", branding.ToQuotationProfile()!.Email);
        Assert.Empty(branding.ToQuotationProfile()!.Services);

        Assert.Null(await ((ICompanyBrandingProvider)service).GetAsync(Guid.NewGuid()));
        Assert.Null(await ((ICompanyBrandingProvider)service).GetAsync(null));

        // Left out, the certificate title and issuer take the name.
        await service.SaveAsync(manager.Id, Request() with { CertificateTitle = null, IssuerName = null });
        var plain = await ((ICompanyBrandingProvider)service).GetAsync(manager.Id);
        Assert.Equal("Acme Inspection Co.", plain!.CertificateTitle);
        Assert.Equal("Acme Inspection Co.", plain.IssuerName);
    }

    [Fact]
    public void TheEmailSignatureAndItsLogoComeFromTheTeamsCompanyOrTheBuiltInOne()
    {
        var company = new CompanyBranding(
            "Acme", "Acme", "Acme", string.Empty, "Cairo", [], [], "www.acme.com", string.Empty, Png, null, "#112233", "#445566");
        var builtIn = new FixedBranding(new EmailBranding("Integrity", "Alexandria", "www.integrity-intl.com", null));

        Assert.Equal("Acme", EmailLayout.BrandingFor(company, builtIn)!.Get().CompanyName);
        Assert.Same(builtIn, EmailLayout.BrandingFor(null, builtIn));
        Assert.Null(EmailLayout.BrandingFor(null, null));

        var team = Guid.NewGuid();
        Assert.Equal($"/api/v1/branding/{team}/logo.png", EmailLayout.PreviewLogoFor(team, company));
        Assert.Equal(EmailLayout.PreviewLogoPath, EmailLayout.PreviewLogoFor(team, null));
        Assert.Equal(EmailLayout.PreviewLogoPath, EmailLayout.PreviewLogoFor(team, company with { LogoPng = null }));

        // A company with its own details never signs with the first customer's logo; only the built-in details carry it.
        var builtInWithLogo = new FixedBranding(new EmailBranding("Integrity", "Alexandria", "www.integrity-intl.com", [1, 2, 3]));
        Assert.Equal(Png, EmailLayout.BrandingFor(company, builtInWithLogo)!.Get().LogoPng);
        Assert.Null(EmailLayout.BrandingFor(company with { LogoPng = null }, builtInWithLogo)!.Get().LogoPng);
        Assert.Equal([1, 2, 3], EmailLayout.BrandingFor(company with { LogoPng = null, UsesBuiltInDetails = true }, builtInWithLogo)!.Get().LogoPng);
    }

    [Fact]
    public void ACertificateAndAQuotationOfAnotherCompanyAreDrawnWithoutTheBuiltInIdentity()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddPdfGeneration(new ConfigurationBuilder().Build());
        using var provider = services.BuildServiceProvider();
        var generator = provider.GetRequiredService<IPdfGenerator>();
        var company = new CompanyBranding(
            "Acme Inspection Co.", "Acme Inspection", "Acme Inspection Services", "Safety.", "Cairo", ["+20 1"], ["info@acme.com"],
            "www.acme.com", "Mona Hassan", Png, null, "#6E2896", "#F28C28");

        var certificate = Certificate(company);
        var quotation = Quotation(company);

        Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(generator.Generate(certificate).Content, 0, 5));
        // Without a logo or accreditation marks of its own, a company gets no images at all, never the first customer's:
        // leaving out its 1 pixel image cannot make the file bigger.
        var withLogo = generator.Generate(certificate).Content.Length;
        var withoutLogo = generator.Generate(certificate with { Company = company with { LogoPng = null } }).Content.Length;
        Assert.True(withoutLogo <= withLogo, $"{withoutLogo} should not be bigger than {withLogo}: no built-in logo");
        var withMarks = generator.Generate(certificate with { Company = company with { AccreditationsPng = Png } }).Content.Length;
        Assert.True(withLogo <= withMarks, $"{withLogo} should not be bigger than {withMarks}: no built-in accreditation marks");
        var quotationWithLogo = generator.Generate(quotation).Content.Length;
        var quotationWithoutLogo = generator.Generate(quotation with { Branding = company with { LogoPng = null } }).Content.Length;
        Assert.True(quotationWithoutLogo <= quotationWithLogo, $"{quotationWithoutLogo} should not be bigger than {quotationWithLogo}: no built-in logo");

        // The built-in company details with a logo of their own are drawn too (the built-in texts, no cover).
        var imagesOnly = company with { UsesBuiltInDetails = true };
        Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(generator.Generate(Certificate(imagesOnly)).Content, 0, 5));
        Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(generator.Generate(Quotation(imagesOnly) with { Company = null }).Content, 0, 5));

        // Without the first customer's cover and texts, the quotation is a smaller document.
        var own = generator.Generate(quotation).Content.Length;
        var builtIn = generator.Generate(quotation with { Company = null, Branding = null }).Content.Length;
        Assert.True(own < builtIn, $"{own} should be smaller than {builtIn}");
    }

    [Fact]
    public void TheHeaderEmailsAreTheManagersAndTheCoordinatorsOnceEach()
    {
        var model = Certificate(null);

        Assert.Empty(model.ContactEmails());
        Assert.Equal(["manager@acme.com", "coordinator@acme.com"], (model with { ManagerEmail = "manager@acme.com", CoordinatorEmail = " coordinator@acme.com " }).ContactEmails());
        Assert.Equal(["manager@acme.com"], (model with { ManagerEmail = "manager@acme.com", CoordinatorEmail = "MANAGER@acme.com" }).ContactEmails());
        Assert.Equal(["coordinator@acme.com"], (model with { ManagerEmail = null, CoordinatorEmail = "coordinator@acme.com" }).ContactEmails());
    }

    [Fact]
    public void ADomainProfileKeepsOnlyWhatIsValid()
    {
        var profile = CompanyProfile.Create(Guid.NewGuid());
        profile.Update("Acme", null, null, null, "Cairo", ["+20 1", "+20 1", " "], ["a@acme.com"], null, null, null, null);

        Assert.Equal(["+20 1"], profile.Phones);
        Assert.Equal(CompanyProfile.DefaultPrimaryColor, profile.PrimaryColor);
        Assert.Throws<ArgumentException>(() => profile.SetLogo(new byte[CompanyProfile.MaxLogoBytes + 1]));
        Assert.Throws<ArgumentException>(() => profile.SetLogo([1, 2, 3]));
        profile.SetLogo(Png);
        Assert.NotNull(profile.LogoPng);
        profile.SetLogo(null);
        Assert.Null(profile.LogoPng);
        Assert.Throws<ArgumentException>(() => CompanyProfile.Create(Guid.Empty));
    }

    // A tiny file can declare a huge picture, which would be decoded into memory every time a PDF is drawn.
    [Theory]
    [InlineData(4001, 10)]
    [InlineData(10, 4001)]
    [InlineData(30_000, 30_000)]
    [InlineData(0, 10)]
    public void ACompanyImageWiderOrTallerThan4000PixelsIsRefused(int width, int height)
    {
        var profile = CompanyProfile.Create(Guid.NewGuid());

        Assert.Contains("pixels", Assert.Throws<ArgumentException>(() => profile.SetLogo(PngOf(width, height))).Message);
        Assert.Contains("pixels", Assert.Throws<ArgumentException>(() => profile.SetAccreditations(PngOf(width, height))).Message);
        Assert.Null(profile.LogoPng);
        Assert.Null(profile.AccreditationsPng);
    }

    [Fact]
    public void ACompanyImageOf4000PixelsASideIsAccepted()
    {
        var profile = CompanyProfile.Create(Guid.NewGuid());

        profile.SetLogo(PngOf(4000, 4000));
        profile.SetAccreditations(PngOf(4000, 400));

        Assert.NotNull(profile.LogoPng);
        Assert.NotNull(profile.AccreditationsPng);
    }

    // The 1 x 1 PNG with another size written in its header: only the header is read when a picture is accepted.
    private static byte[] PngOf(int width, int height)
    {
        var png = (byte[])Png.Clone();
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(16), width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(20), height);
        return png;
    }

    private sealed class FixedBranding(EmailBranding branding) : IEmailBranding
    {
        public EmailBranding Get() => branding;
    }

    private static CertificatePdfModel Certificate(CompanyBranding? company) =>
        CertificatePdfTests.Model(Inspecta.Application.Certificates.CertificateTemplateCatalog.Resolve("Forklift Truck").Item!) with { Company = company, ManagerEmail = null, CoordinatorEmail = null };

    private static QuotationPdfModel Quotation(CompanyBranding company) => new(
        "ACM/001/2026 rev01", "QT-2026-0001", "Delta Steel Co.", "Ahmed", "Forklift Truck", DateTimeOffset.UtcNow,
        DateTimeOffset.UtcNow.AddDays(30), 30, "Hager", "Coordinator", null,
        [new QuotationPdfItem("Forklift", "Forklift inspection", null, 2, 150000, "Unit")],
        ["Visual and function test"], ["Prices exclude VAT."], company.ToQuotationProfile(), company);

    public void Dispose() => connection.Dispose();
}
