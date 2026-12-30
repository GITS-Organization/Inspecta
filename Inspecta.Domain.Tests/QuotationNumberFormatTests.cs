using Inspecta.Domain.Entities;

namespace Inspecta.Domain.Tests;

/// <summary>How a company writes its quotation numbers, which number comes next, and when two numbers are the same one.</summary>
public sealed class QuotationNumberFormatTests
{
    private static readonly DateOnly Today = new(2026, 12, 31);

    private static QuotationNumberFormat Format(string pattern = "INT/{number}/{year} rev01", int startAt = 614, bool restarts = false, int minDigits = 1)
    {
        var format = QuotationNumberFormat.Create(Guid.NewGuid());
        format.Update(pattern, startAt, restarts, minDigits, null, Today);
        return format;
    }

    private static (int, int?)[] Taken(QuotationNumberFormat format, params string[] numbers) =>
        numbers.Select(number => format.Read(TakenQuotationNumber.KeyOf(number))).OfType<(int, int?)>().ToArray();

    [Theory]
    [InlineData("INT/612/2026 rev01", "int/612/2026")]
    [InlineData("INT/612/2026 rev01", " INT / 612 / 2026  REV 07 ")]
    [InlineData("INT/612/2026", "INT/612/2026rev2")]
    [InlineData("INT/612/2026", "INT/612/2026-rev01")]
    [InlineData("INT/612/2026", "INT/612/2026 / Rev.01")]
    [InlineData("INT/612/2026", "INT/612/2026 rev-3")]
    public void CaseSpacesAndTheRevisionDoNotMakeAnotherNumber(string one, string other) =>
        Assert.Equal(TakenQuotationNumber.KeyOf(one), TakenQuotationNumber.KeyOf(other));

    [Theory]
    [InlineData("INT/612/2026", "INT/613/2026")]
    [InlineData("INT/612/2026", "INT/612/2027")]
    [InlineData("PREV12", "PREV13")]
    [InlineData("rev01", "rev02")]
    public void DifferentNumbersStayDifferent(string one, string other) =>
        Assert.NotEqual(TakenQuotationNumber.KeyOf(one), TakenQuotationNumber.KeyOf(other));

    [Theory]
    [InlineData("INT/612/2026 rev03", "INT/612/2026")]
    [InlineData("  INT/612/2026 ", "INT/612/2026")]
    [InlineData("rev01", "rev01")]
    [InlineData("PREV12", "PREV12")]
    public void TheListShowsTheNumberWithoutItsRevision(string typed, string shown) =>
        Assert.Equal(shown, TakenQuotationNumber.WithoutRevision(typed));

    [Theory]
    [InlineData("INT/{number}/{year} rev01", 1, "INT/614/2026 rev01")]
    [InlineData("INT-{number}-{yy}", 4, "INT-0614-26")]
    [InlineData("INT-{number}-{month}", 1, "INT-614-12")]
    [InlineData("{year}{number}", 5, "202600614")]
    public void ANumberIsWrittenTheWayTheCompanyWritesIt(string pattern, int minDigits, string expected) =>
        Assert.Equal(expected, Format(pattern, minDigits: minDigits).Render(614, Today));

    [Theory]
    [InlineData("INT/{number}/{year} rev01", "INT/0613/2026 rev04", 613, 2026)]
    [InlineData("INT-{number}-{yy}", "int-7-25", 7, 2025)]
    [InlineData("INT-{number}-{month}", "INT-612-07", 612, null)]
    [InlineData("{year}{number}", "202600614", 614, 2026)]
    public void ANumberInTheFormatIsReadBack(string pattern, string typed, int number, int? year) =>
        Assert.Equal((number, year), Format(pattern).Read(TakenQuotationNumber.KeyOf(typed)));

    [Theory]
    [InlineData("465465465")]
    [InlineData("QT-2026-21DC80")]
    [InlineData("INT/abc/2026")]
    [InlineData("INT/99999999999999/2026")]
    [InlineData("XINT/612/2026")]
    public void ANumberInAnotherShapeIsNotPartOfTheSequence(string typed) =>
        Assert.Null(Format().Read(TakenQuotationNumber.KeyOf(typed)));

    [Fact]
    public void TheFirstSuggestionIsTheNumberTheCompanyStartsAt() => Assert.Equal(614, Format().NextFree([], Today));

    [Fact]
    public void TheNextOneSkipsNumbersThatAreTaken()
    {
        var format = Format();

        Assert.Equal(617, format.NextFree(Taken(format, "INT/614/2026", "INT/615/2026 rev02", "INT/616/2026"), Today));
    }

    [Fact]
    public void AFarNumberTypedByMistakeDoesNotMoveTheSequence()
    {
        var format = Format();

        Assert.Equal(615, format.NextFree(Taken(format, "INT/614/2026", "INT/900/2026", "465465465"), Today));
    }

    [Fact]
    public void WithoutAYearlyRestartTheNewYearContinuesAndDoesNotReuseANumber()
    {
        var format = Format();

        Assert.Equal(615, format.NextFree(Taken(format, "INT/614/2026"), new DateOnly(2027, 1, 1)));
    }

    [Fact]
    public void WithAYearlyRestartTheNewYearStartsFromOne()
    {
        var format = Format(restarts: true);
        var taken = Taken(format, "INT/614/2026", "INT/1/2027");

        Assert.Equal(615, format.NextFree(taken, Today));
        Assert.Equal(2, format.NextFree(taken, new DateOnly(2027, 1, 1)));
    }

    [Fact]
    public void SavingTheSameStartAgainNextYearDoesNotMakeAYearlySequenceJump()
    {
        var format = Format(restarts: true);
        var march = new DateOnly(2027, 3, 1);

        format.Update("INT/{number}/{year} rev01", 614, true, 3, null, march);
        Assert.Equal(1, format.NextFree([], march));

        format.Update("INT/{number}/{year} rev01", 41, true, 3, null, march);
        Assert.Equal(41, format.NextFree([], march));
    }

    [Theory]
    [InlineData(null, 1, false, 1, "number format")]
    [InlineData("INT/{year}", 1, false, 1, "{number}")]
    [InlineData("INT/{number}/{number}", 1, false, 1, "once")]
    [InlineData("INT/{serial}/{number}", 1, false, 1, "{serial}")]
    [InlineData("INT/{number", 1, false, 1, "{number}")]
    [InlineData("INT-{number}", 1, true, 1, "{year}")]
    [InlineData("INT-{number}", 0, false, 1, "start")]
    [InlineData("INT-{number}", 1, false, 9, "digits")]
    [InlineData("INT {year} rev{number}", 1, false, 1, "revision")]
    [InlineData("A-VERY-LONG-COMPANY-REFERENCE-THAT-NEVER-ENDS-AND-GOES-ON-{number}", 1, false, 1, "long")]
    public void AFormatThatCannotWorkIsRefusedWithTheReason(string? pattern, int startAt, bool restarts, int minDigits, string reason)
    {
        var error = Assert.Throws<ArgumentException>(() => Format(pattern!, startAt, restarts, minDigits));

        Assert.Contains(reason, error.Message, StringComparison.OrdinalIgnoreCase);
    }
}
