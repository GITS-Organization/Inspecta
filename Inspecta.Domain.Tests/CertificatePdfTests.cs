using System.Text;
using Inspecta.Application.Certificates;
using Inspecta.Application.Pdf;
using Inspecta.Application.Pdf.Models;
using Inspecta.Infrastructure.Pdf;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Inspecta.Domain.Tests;

/// <summary>The printed Report of Thorough Examination: every machine of the catalogue in Integrity's form.</summary>
public sealed class CertificatePdfTests : IDisposable
{
    private readonly ServiceProvider provider;
    private readonly IPdfGenerator generator;

    public CertificatePdfTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddPdfGeneration(new ConfigurationBuilder().Build());
        provider = services.BuildServiceProvider();
        generator = provider.GetRequiredService<IPdfGenerator>();
    }

    public void Dispose() => provider.Dispose();

    [Fact]
    public void EveryCatalogueMachinePrintsOnOnePageAndItsChecklistOnASecond()
    {
        var wrong = new List<string>();
        foreach (var item in CertificateTemplateCatalog.Items)
        {
            var expected = CertificateTemplateCatalog.Find(item.Template)!.Checklist.Count > 0 ? 2 : 1;
            var pages = Pages(generator.Generate(Model(item)).Content);
            if (pages != expected) wrong.Add($"{item.Name}: {pages} pages, {expected} expected");
        }

        Assert.Empty(wrong);
    }

    [Fact]
    public void ADefectReportWithLongTextsKeepsItsPages()
    {
        var item = CertificateTemplateCatalog.Resolve("Forklift Truck").Item!;
        var model = Model(item) with
        {
            Conclusion = "Unsatisfactory",
            Questionnaire = Questionnaire(Words(600), Words(200), Words(100), Words(100))
        };

        Assert.Equal(2, Pages(generator.Generate(model).Content));
    }

    [Fact]
    public void LongAnswersOfASatisfactoryCertificatePrintUnderTheirQuestions()
    {
        var item = CertificateTemplateCatalog.Resolve("Forklift Truck").Item!;
        var model = Model(item) with { Questionnaire = Questionnaire(Words(200), Words(200), Words(100), Words(100)) };

        Assert.Equal(2, Pages(generator.Generate(model).Content));
    }

    [Theory]
    [InlineData("Satisfactory", 1000)]
    [InlineData("Satisfactory", 800)]
    [InlineData("Satisfactory", 400)]
    [InlineData("Unsatisfactory", 1000)]
    [InlineData("Unsatisfactory", 100)]
    public void AGearCertificateFilledToItsPageBudgetIsOnePage(string conclusion, int serialLength)
    {
        // The gear with the longest text in its Description box.
        var item = CertificateTemplateCatalog.Items.Where(value => value.Gear).MaxBy(value => value.Description?.Length ?? 0)!;
        var serials = string.Join(", ", Enumerable.Range(1, 400).Select(number => "CS-26-" + number.ToString("0000")))[..serialLength];
        // The page budget: the serial text, the Description box and the four free texts share it.
        var each = (SerialNumbers.PageBudget - serialLength - item.Description!.Length) / 4;
        var model = Model(item, serials) with
        {
            Conclusion = conclusion,
            ClientAddress = "Plot 14, Third Industrial Zone, 10th of Ramadan City, Sharqia Governorate, Egypt",
            Inspector = new CertificatePdfPerson("Karim Adel Abd El Rahman", "Lifts, Lifting equipment, Pressure vessels", Drawn()),
            TestType = new TestTypeSelection([TestTypes.VisualFunction, TestTypes.LoadTest, TestTypes.Ndt, TestTypes.Other], "Magnetic particle inspection"),
            Questionnaire = new CertificatePdfQuestionnaire(
                false, true, false, true, true, false, Words(each), true, true, new DateOnly(2026, 12, 20), Words(each), Words(each), Words(each))
        };

        Assert.Equal(1, Pages(generator.Generate(model).Content));
    }

    [Fact]
    public void SignaturesAreDrawnOnTheCertificate()
    {
        var item = CertificateTemplateCatalog.Resolve("Forklift Truck").Item!;
        var unsigned = Model(item) with { Inspector = new CertificatePdfPerson("Karim"), Reviewer = new CertificatePdfPerson("Mona") };
        var signed = unsigned with
        {
            Inspector = new CertificatePdfPerson("Karim", null, Drawn()),
            Reviewer = new CertificatePdfPerson("Mona", null, new CertificatePdfSignature(null, Convert.FromBase64String(CertificateSignatureTests.Png)))
        };

        var without = generator.Generate(unsigned).Content;
        var with = generator.Generate(signed).Content;

        Assert.True(with.Length > without.Length);
        Assert.Equal(Pages(without), Pages(with));
    }

    [Fact]
    public void ADrawingThatCannotBeReadLeavesTheSignatureBlank()
    {
        var item = CertificateTemplateCatalog.Resolve("Forklift Truck").Item!;
        var model = Model(item) with { Inspector = new CertificatePdfPerson("Karim", null, new CertificatePdfSignature("not json", [1, 2, 3])) };

        Assert.Equal(2, Pages(generator.Generate(model with { Reviewer = null }).Content));
    }

    [Theory]
    [InlineData("inspectedItem", "Concrete Mixer Truck / Vehicle", "Pickup", "Pickup")]
    [InlineData("inspectedItem", "Concrete Mixer Truck / Vehicle", "", "Concrete Mixer Truck / Vehicle")]
    public void AMachineWhoseNameTheInspectorWritesPrintsWhatWasWritten(string key, string name, string written, string printed)
    {
        var template = CertificateTemplateCatalog.Find("concrete_mixer")!;

        var columns = CertificateItemTable.Columns(template, name, field => field.Key == key ? written : null);

        Assert.Equal(new CertificatePdfField("Inspected Item", printed), columns[0][0]);
    }

    [Fact]
    public void TheItemTableFollowsTheLayoutOfTheFormAndCarriesTheUnits()
    {
        var template = CertificateTemplateCatalog.Find("telescopic_crane")!;

        var columns = CertificateItemTable.Columns(template, "Telescopic Mobile Crane", field => field.Key == "boomLength" ? "40" : null);

        Assert.Equal(3, columns.Count);
        Assert.Equal(new CertificatePdfField("Inspected Item", "Telescopic Mobile Crane"), columns[0][0]);
        Assert.Equal(new CertificatePdfField("Boom Length:", "40", "m"), columns[1][0]);
        Assert.Equal("40 m", columns[1][0].Printed);
        Assert.Equal("ton", columns[1][1].Printed); // an empty box keeps its unit, as on the paper form
        Assert.Equal("N/A", new CertificatePdfField("Radius:", "N/A", "m").Printed);
        Assert.Equal("40 m", new CertificatePdfField("Radius:", "40 m", "m").Printed);
    }

    // ---- Helpers ------------------------------------------------------------------------------------------------

    internal static CertificatePdfSignature Drawn() => new("[[0.05,0.7,0.2,0.2,0.35,0.8,0.5,0.35,0.65,0.7,0.95,0.3]]", null);

    private static CertificatePdfQuestionnaire Questionnaire(string defect, string repairs, string tests, string? note) =>
        new(false, true, false, true, true, false, defect, false, false, null, repairs, tests, note);

    private static string Words(int length) =>
        string.Join(' ', Enumerable.Repeat("The sling shows wear near the hook and must be replaced.", length / 50 + 2))[..length];

    /// <summary>A certificate of this catalogue machine filled the way a normal inspection fills it.</summary>
    internal static CertificatePdfModel Model(CatalogItem item, string serial = "SN-2026-0001")
    {
        var template = CertificateTemplateCatalog.Find(item.Template)!;
        var columns = CertificateItemTable.Columns(template, item.PrintedName ?? item.Name, field => field.Key switch
        {
            "serialNumber" => serial,
            "manufacturer" => "Toyota Material Handling",
            "description" => item.Description,
            "swl" => "25 tonnes",
            "quantity" => "1000",
            _ => field.Default ?? (field.Unit is null ? "Satisfactory" : "25")
        });
        return new CertificatePdfModel(
            "CERT-2026-0001", new DateTimeOffset(2026, 12, 3, 0, 0, 0, TimeSpan.Zero), false, "Delta Steel Co.",
            "10th of Ramadan - Zone B3", "Ahmed Rafat", new DateOnly(2026, 12, 1), new DateOnly(2027, 11, 30),
            item.PrintedName ?? item.Name, item.Standards, new TestTypeSelection([TestTypes.VisualFunction, TestTypes.LoadTest], null),
            "Satisfactory", columns, Questionnaire("NONE", "N/A", "NONE", null),
            template.Checklist.Select(section => new CertificatePdfSection(section.Title,
                section.Items.Select(row => new CertificatePdfRow(row.Label, "Yes", null)).ToArray())).ToArray(),
            new CertificatePdfPerson("Karim Adel", "Lifts, Lifting equipment", Drawn()),
            new CertificatePdfPerson("Mona Manager", null, Drawn()),
            "https://example.com/verify/ABCD", null, "ibrahim@example.com", "hager@example.com", template.ChecklistLeft);
    }

    internal static int Pages(byte[] pdf) =>
        System.Text.RegularExpressions.Regex.Matches(Encoding.Latin1.GetString(pdf), @"/Type\s*/Page(?![s\w])").Count;
}

/// <summary>Turns on the engine's check for missing letters, a setting of the whole process: these tests run on their own.</summary>
[CollectionDefinition(nameof(GlyphCheck), DisableParallelization = true)]
public sealed class GlyphCheck;

[Collection(nameof(GlyphCheck))]
public sealed class ArabicPdfTests
{
    [Fact]
    public void ArabicNamesPrintWithLettersNotBoxes()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddPdfGeneration(new ConfigurationBuilder().Build());
        using var provider = services.BuildServiceProvider();
        var model = CertificatePdfTests.Model(CertificateTemplateCatalog.Resolve("Forklift Truck").Item!) with
        {
            ClientName = "شركة النور للصناعات",
            ClientAddress = "المنطقة الصناعية الثالثة، العاشر من رمضان",
            ClientRepresentative = "م. محمد عبد الرحمن",
            Inspector = new CertificatePdfPerson("كريم عادل", "مهندس رفع")
        };
        QuestPDF.Settings.CheckIfAllTextGlyphsAreAvailable = true;
        try
        {
            var file = provider.GetRequiredService<IPdfGenerator>().Generate(model);

            Assert.Equal(2, CertificatePdfTests.Pages(file.Content));
        }
        finally
        {
            QuestPDF.Settings.CheckIfAllTextGlyphsAreAvailable = false;
        }
    }
}
