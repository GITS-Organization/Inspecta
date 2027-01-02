using System.Text;
using System.Text.RegularExpressions;
using Inspecta.Application.Pdf;
using Inspecta.Application.Pdf.Models;
using Inspecta.Domain.Entities;
using Inspecta.Infrastructure.Pdf;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Inspecta.Domain.Tests;

/// <summary>
/// A company can fill every limit of its quotation content, with words that never break. Both layouts must still draw it, and the built-in
/// proposal must keep its twelve pages when only the contacts are at their limits.
/// </summary>
public sealed class QuotationLayoutLimitsTests
{
    private static string Word(char letter, int length) => new(letter, length);

    private static QuotationContacts FullContacts() => new QuotationContacts(
        [Word('a', CompanyQuotationContent.MaxAddress), Word('b', CompanyQuotationContent.MaxAddress), Word('c', CompanyQuotationContent.MaxAddress)],
        [Word('1', CompanyQuotationContent.MaxPhone), Word('2', CompanyQuotationContent.MaxPhone), Word('3', CompanyQuotationContent.MaxPhone)],
        new[] { 0, 1, 2 }.Select(index => Word((char)('d' + index), CompanyQuotationContent.MaxEmail - 5) + "@x.co").ToArray(),
        Word('w', CompanyQuotationContent.MaxWebsite));

    private static QuotationCompanyContent FullContent() => new(
        Enumerable.Range(0, CompanyQuotationContent.MaxTermSections)
            .Select(index => new QuotationTermsSection(
                Word('T', CompanyQuotationContent.MaxTermTitle),
                Enumerable.Range(0, CompanyQuotationContent.MaxPointsPerSection).Select(_ => Word('p', CompanyQuotationContent.MaxPoint)).ToArray(),
                ShowBankAccounts: index == 1))
            .ToArray(),
        Enumerable.Range(0, CompanyQuotationContent.MaxBankAccounts)
            .Select(_ => new QuotationBankAccount(
                Word('B', CompanyQuotationContent.MaxBankName), Word('K', CompanyQuotationContent.MaxBankName), Word('E', CompanyQuotationContent.MaxCurrency),
                Word('9', CompanyQuotationContent.MaxAccountNumber), Word('I', CompanyQuotationContent.MaxIban), "CIBEEGCX089"))
            .ToArray(),
        FullContacts());

    private static CompanyBranding Nour() => new(
        "Nour Inspection", "Nour Inspection", "Nour Inspection", "", "12 Nile St", ["+20 1"], ["info@nour.example"], "nour.example", "", null, null, "#112233", "#445566");

    private static ServiceProvider Provider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddPdfGeneration(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build());
        return services.BuildServiceProvider();
    }

    private static int PageCount(byte[] pdf)
    {
        var matches = Regex.Matches(Encoding.Latin1.GetString(pdf), @"/Count (\d+)");
        return matches.Count == 0 ? -1 : matches.Max(match => int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void TheBuiltInProposalKeepsTwelvePagesWithEveryContactAtItsLimit()
    {
        using var provider = Provider();
        var content = BuiltInQuotationContent.Instance with { Contacts = FullContacts() };

        var pdf = provider.GetRequiredService<IPdfGenerator>().Generate(QuotationCompanyContentTests.Model() with { Content = content });

        Assert.Equal(12, PageCount(pdf.Content));
    }

    [Fact]
    public void TheBuiltInProposalKeepsTwelvePagesWithTwoSignatoriesAndTheClientsDetailsAtTheirLimits()
    {
        using var provider = Provider();
        var generator = provider.GetRequiredService<IPdfGenerator>();
        var longSignatory = new QuotationSignatory(
            Word('N', CompanyQuotationContent.MaxSignatoryName), Word('T', CompanyQuotationContent.MaxSignatoryTitle),
            Word('1', CompanyQuotationContent.MaxPhone), Word('m', CompanyQuotationContent.MaxEmail - 5) + "@x.co");
        var content = BuiltInQuotationContent.Instance with { Signatories = [longSignatory, longSignatory] };
        var client = new QuotationClientDetails(Word('1', 40), Word('c', 300) + "@x.co", Word('a', Domain.Entities.Client.MaxAddressLength));

        var withBoth = generator.Generate(QuotationCompanyContentTests.Model() with { Content = content, Client = client, HeaderTitle = Word('H', 100), Subject = Word('S', 200) });
        var manyLines = string.Join('\n', Enumerable.Repeat("+20 100", 40));
        var typedLines = generator.Generate(QuotationCompanyContentTests.Model() with { Client = new QuotationClientDetails(manyLines, manyLines, manyLines) });
        var arabic = string.Join(' ', Enumerable.Repeat("المنطقة الصناعية", 40));
        var arabicCover = generator.Generate(QuotationCompanyContentTests.Model() with
        {
            Client = new QuotationClientDetails(arabic, arabic, arabic), ClientName = arabic[..200], ContactName = arabic[..200], Subject = arabic[..Domain.Entities.Quote.MaxSubjectLength], HeaderTitle = "Cranes"
        });
        var onlyClient = generator.Generate(QuotationCompanyContentTests.Model() with { Client = client });
        var empty = generator.Generate(QuotationCompanyContentTests.Model() with { Content = BuiltInQuotationContent.Instance with { Signatories = [] } });

        Assert.Equal(12, PageCount(withBoth.Content));
        Assert.Equal(12, PageCount(onlyClient.Content));
        Assert.Equal(12, PageCount(typedLines.Content));
        Assert.Equal(12, PageCount(arabicCover.Content));
        Assert.Equal(12, PageCount(empty.Content)); // no signatories: the coordinator signs, as before
    }

    // The totals share the height of the notes box, which is measured while drawing: whatever room is left under the services table
    // (none, some or the whole page) and however many lines the notes take, the document must still be drawn.
    [Fact]
    public void TheBuiltInProposalDrawsTheTotalsWhereverTheServicesTableEnds()
    {
        using var provider = Provider();
        var generator = provider.GetRequiredService<IPdfGenerator>();
        var model = QuotationCompanyContentTests.Model();
        string[][] notes =
        [
            ["Short."],
            Enumerable.Repeat(Word('n', 55), 20).ToArray(),
            [string.Join('\n', Enumerable.Repeat("line", 60))],
            Enumerable.Repeat("A short note.", 60).ToArray()
        ];

        foreach (var set in notes)
        foreach (var items in new[] { 1, 6, 9, 11, 13, 15, 17, 20, 40 })
        {
            var pdf = generator.Generate(model with { Items = Enumerable.Repeat(model.Items[0], items).ToArray(), Notes = set });
            Assert.True(PageCount(pdf.Content) >= 12);
        }
    }

    [Fact]
    public void TheBuiltInProposalDrawsEveryLimitFilledWithWordsThatNeverBreak()
    {
        using var provider = Provider();

        var pdf = provider.GetRequiredService<IPdfGenerator>().Generate(
            QuotationCompanyContentTests.Model() with { Content = FullContent(), PreparedByTitle = Word('J', 100), PreparedByPhone = Word('1', 40), PreparedByEmail = Word('m', 300) + "@x.co" });

        Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdf.Content, 0, 5));
        Assert.True(PageCount(pdf.Content) > 12);
    }

    [Fact]
    public void TheEarlierLayoutDrawsEveryLimitFilledWithWordsThatNeverBreak()
    {
        using var provider = Provider();
        var own = Nour();

        var pdf = provider.GetRequiredService<IPdfGenerator>().Generate(
            QuotationCompanyContentTests.Model() with
            {
                Branding = own,
                Company = own.ToQuotationProfile(),
                Content = FullContent(),
                PreparedByTitle = Word('J', 100),
                PreparedByPhone = Word('1', 40),
                PreparedByEmail = Word('m', 300) + "@x.co"
            });

        Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdf.Content, 0, 5));
        Assert.True(PageCount(pdf.Content) > 5);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATableFilledToItsLimitsWithWordsThatNeverBreakIsDrawn(bool builtIn)
    {
        using var provider = Provider();
        var amount = PdfMoney.Number(QuoteItem.MaxRowPiastres - 1);
        var rows = Enumerable.Range(0, Domain.Entities.Quote.MaxRows).Select(index => new QuotationPdfItem(
            "Service", Word('d', QuoteItem.MaxDescriptionLength), null, 1, null, "Per Visit",
            index % 2 == 0
                ? new QuotationPdfCells(Word('u', QuoteItem.MaxUnitLength), Word('8', QuoteItem.MaxQuantityLength), amount, "USD", amount, QuoteItem.MaxRowPiastres - 1)
                : new QuotationPdfCells(Word('u', QuoteItem.MaxUnitLength), Word('q', QuoteItem.MaxQuantityLength), Word('p', QuoteItem.MaxPriceTextLength), "", Word('w', QuoteItem.MaxAmountTextLength), 0))).ToArray();
        var model = QuotationCompanyContentTests.Model() with
        {
            Items = rows,
            ScopeOfWork = [],
            Headings = Enumerable.Repeat(Word('H', Domain.Entities.Quote.MaxHeadingLength), 5).ToArray(),
            Currency = "USD",
            DiscountPercent = 10,
            VatPercent = 14
        };
        if (!builtIn) model = model with { Branding = Nour(), Company = Nour().ToQuotationProfile() };

        var pdf = provider.GetRequiredService<IPdfGenerator>().Generate(model);

        Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdf.Content, 0, 5));
    }
}
