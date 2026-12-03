using System.Security.Claims;
using Inspecta.Application.Contracts.Auth;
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

/// <summary>The signature a user registers in their profile for certificates: drawn strokes or an uploaded picture.</summary>
public sealed class CertificateSignatureTests : IDisposable
{
    internal const string Strokes = "[[0.1,0.2,0.5,0.6,0.9,0.4]]";

    /// <summary>A real 1 x 1 PNG.</summary>
    internal const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";

    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private readonly DbContextOptions<InspectaDbContext> options;
    private readonly ServiceProvider pdfServices;
    private readonly AppUser user = AppUser.Create("inspector@example.com", "Eng. Karim", UserRole.Inspector, managerId: Guid.NewGuid());

    public CertificateSignatureTests()
    {
        connection.Open();
        options = new DbContextOptionsBuilder<InspectaDbContext>().UseSqlite(connection).Options;
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddPdfGeneration(new ConfigurationBuilder().Build());
        pdfServices = services.BuildServiceProvider();
        using var db = CreateContext();
        db.Database.EnsureCreated();
        db.Users.Add(user);
        db.SaveChanges();
    }

    private InspectaDbContext CreateContext() => new(options, new CurrentTenant(new HttpContextAccessor
    {
        HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("role", "admin")], "test")) }
    }));

    private async Task<CertificateSignatureResponse> Save(string? strokes = null, string? image = null)
    {
        await using var db = CreateContext();
        return await Service(db).SaveAsync(user.Id, new SaveCertificateSignatureRequest { Strokes = strokes, ImageBase64 = image });
    }

    private CertificateSignatureService Service(InspectaDbContext db) =>
        new(new EfUserRepository(db), new EfSignatureImageRepository(db), new PdfImageReader());

    [Fact]
    public async Task ADrawingAndAPictureReplaceEachOtherAndSendingNothingRemovesTheSignature()
    {
        var drawn = await Save(strokes: Strokes);
        Assert.True(drawn.HasSignature);
        Assert.Equal(Strokes, drawn.Strokes);
        Assert.Null(drawn.ImageBase64);

        var picture = await Save(image: "data:image/png;base64," + Png);
        Assert.Null(picture.Strokes);
        Assert.Equal(Png, picture.ImageBase64);
        Assert.Equal("image/png", picture.ImageContentType);
        await Save(image: Png); // the same picture is kept once

        var removed = await Save();
        Assert.False(removed.HasSignature);
        await using var db = CreateContext();
        Assert.Equal(1, await db.SignatureImages.CountAsync());
        Assert.Null(db.Users.Single(value => value.Id == user.Id).CertificateSignature);
        Assert.False((await Service(db).GetAsync(user.Id)).HasSignature);
    }

    [Theory]
    [InlineData("bm90IGEgcGljdHVyZQ==")] // not a picture
    [InlineData("%%%")] // not base64
    [InlineData("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAA=")] // a PNG cut after its header
    public async Task APictureThatCannotBePrintedIsRefusedAndNotStored(string image)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Save(image: image));

        await using var db = CreateContext();
        Assert.Equal(0, await db.SignatureImages.CountAsync());
    }

    [Fact]
    public async Task BothAtOnceOrABadDrawingAreRefused()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Save(Strokes, Png));
        await Assert.ThrowsAsync<ArgumentException>(() => Save(strokes: "[[2,3]]"));
    }

    [Fact]
    public void AHugeOrOversizedPictureIsRefused()
    {
        var wide = Convert.FromBase64String(Png);
        wide[18] = 0x20; // width 8193
        Assert.Contains("pixels", Assert.Throws<ArgumentException>(() => SignatureImage.Create(wide)).Message);
        var large = new byte[SignatureImage.MaxBytes + 1];
        Assert.Contains("300 KB", Assert.Throws<ArgumentException>(() => SignatureImage.Create(large)).Message);
    }

    [Fact]
    public void AJpegIsAcceptedByItsHeader()
    {
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x04, 0x00, 0x00, 0xFF, 0xC0, 0x00, 0x0B, 0x08, 0x00, 0x10, 0x00, 0x20, 0x01, 0x01, 0x11, 0x00];

        Assert.Equal("image/jpeg", SignatureImage.ContentType(SignatureImage.Create(jpeg).Content));
    }

    public void Dispose()
    {
        pdfServices.Dispose();
        connection.Dispose();
    }
}
