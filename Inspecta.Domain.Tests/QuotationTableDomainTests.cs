using Inspecta.Domain.Entities;

namespace Inspecta.Domain.Tests;

/// <summary>The rows, headings and currency of a quotation whose pricing table is written freely.</summary>
public sealed class QuotationTableDomainTests
{
    private static Quote Draft() => Quote.Create(Guid.NewGuid(), 1, 0, DateTimeOffset.UtcNow.AddDays(14), Guid.NewGuid(), requestNumber: "INT/1/2027 rev01");

    private static QuoteItem Row(string? qty = null, long? price = null, long? amount = null, string? word = null, string? description = "Transportation") =>
        QuoteItem.Row(null, null, null, description, "Lump sum", qty, price, null, amount, word);

    [Theory]
    [InlineData("3", 450_000, 1_350_000)]
    [InlineData("٣", 450_000, 1_350_000)]
    [InlineData("1.5", 450_000, 675_000)]
    [InlineData("١٫٥", 450_000, 675_000)]
    [InlineData("1,500", 100, 150_000)]
    [InlineData("1,5", 450_000, 0)]        // not a number: the row has no amount and stops sending, never 15
    [InlineData("1 5", 450_000, 0)]
    [InlineData("0.5", 1, 1)]              // half a piastre goes up
    [InlineData("two", 450_000, 0)]
    [InlineData(null, 450_000, 0)]
    public void TheAmountIsQuantityTimesPriceWhenItIsNotTyped(string? quantity, long price, long expected) =>
        Assert.Equal(expected, Row(quantity, price).TotalPiastres);

    [Fact]
    public void ATypedAmountWinsOverTheMultiplication() => Assert.Equal(1_000_000, Row("3", 450_000, 1_000_000).TotalPiastres);

    [Fact]
    public void AWordIsPrintedAndNotAdded()
    {
        var row = Row("1", 450_000, null, " Included ");
        Assert.Equal(0, row.TotalPiastres);
        Assert.True(row.IsPriced);
        Assert.Equal("Included", row.AmountWord);
    }

    [Theory] [InlineData("5000")] [InlineData("٥٠٠٠")] [InlineData("5000 EGP")]
    public void AnAmountWrittenAsTextIsRefusedSoItIsNeverLeftOutOfTheTotal(string text) =>
        Assert.Throws<ArgumentException>(() => Row(word: text));

    [Fact]
    public void AmountsThatCannotBeRightAreRefused()
    {
        Assert.Throws<ArgumentException>(() => Row(amount: -1));
        Assert.Throws<ArgumentException>(() => Row(amount: 100_000_000_001));
        Assert.Throws<ArgumentException>(() => Row(amount: 5, word: "Included"));          // one or the other
        Assert.Throws<ArgumentException>(() => Row(new string('9', 20), 100_000_000_000));
        Assert.Throws<ArgumentException>(() => Row("999999999", 100_000_000_000));         // the product is over the limit too
    }

    [Fact]
    public void TheEarlierVersionCanStillReadARow()
    {
        Assert.Equal(3, Row("3", 100).Quantity);
        foreach (var text in new[] { "1.5", "0", "99999999999", "two" }) Assert.Equal(1, Row(text, 1).Quantity); // not a whole number from 1 to 1,000,000: 1
        Assert.Equal(100, Row("3", 100).UnitPricePiastres);
        Assert.Equal("Service", Row().Type);
    }

    [Fact]
    public void TheTotalDiscountAndVatFollowTheRows()           // Draft(): a Quote.Create(...) with a number set
    {
        var quote = Draft();
        quote.SetDraftDetails([Row("3", 450_000), Row(amount: 150_000), Row(word: "Included")], null, null);
        quote.SetPricingHeadings(["", "Item", " ", "", "Price for you"]);
        quote.SetDiscount(10m);
        Assert.Equal(1_500_000, quote.SubtotalPiastres);
        Assert.Equal(1_350_000, quote.AmountPiastres);
        Assert.Equal(["No.", "Item", "Unit", "Qty", "Price for you"], quote.GetPricingHeadings());
        Assert.Equal("Included", quote.GetItems()[2].AmountWord); // read back from the stored JSON
    }

    [Fact]
    public void TheWholeQuotationIsInTheChosenCurrency()
    {
        var quote = Draft();
        Assert.Equal("EGP", quote.Currency);
        quote.SetDraftDetails([Row(amount: 30_000), Row(amount: 5_001)], null, null);
        quote.SetPricingHeadings(new string?[5]);
        quote.SetCurrency(" usd ");
        Assert.Equal("USD", quote.Currency);
        Assert.Equal(35_001, quote.SubtotalPiastres);           // the numbers stay as typed, nothing is converted
        quote.SetCurrency(null);
        Assert.Equal("EGP", quote.Currency);
        quote.Send();
        Assert.Throws<InvalidOperationException>(() => quote.SetCurrency("USD"));
    }

    [Theory] [InlineData("KWD")] [InlineData("dollar")] [InlineData("£")]
    public void ACurrencyOutsideTheListIsRefused(string code) => Assert.Throws<ArgumentException>(() => Draft().SetCurrency(code));

    [Fact]
    public void AQuotationWithoutTheTableHasNoHeadings() => Assert.Null(Draft().GetPricingHeadings());

    [Fact]
    public void SendingNeedsAnAmountOnEveryRowADescriptionAndATotal()
    {
        foreach (var rows in new QuoteItem[][] { [Row("3", 450_000), Row()], [Row(amount: 5, description: null)], [Row(word: "Included")] })
        {
            var quote = Draft();
            quote.SetDraftDetails(rows, null, null);
            quote.SetPricingHeadings(new string?[5]);
            Assert.Throws<InvalidOperationException>(() => quote.Send());
        }
    }

    [Fact]
    public void TextsOverTheirLimitAndTooManyRowsAreRefused()
    {
        foreach (var make in new Func<QuoteItem>[]
        {
            () => Row(description: new string('d', 501)), () => Row(qty: new string('1', 21)), () => Row(word: new string('w', 41)),
            () => QuoteItem.Row(null, null, null, "d", new string('u', 41), null, null, null, null, null),
            () => QuoteItem.Row(null, null, null, "d", null, null, null, new string('p', 41), null, null),
            () => QuoteItem.Row(null, null, null, "d", null, null, 5, "As agreed", null, null)
        })
            Assert.Throws<ArgumentException>(() => make());
        Assert.Throws<ArgumentException>(() => Draft().SetDraftDetails(Enumerable.Repeat(Row(amount: 1), 101), null, null));
        Assert.Throws<ArgumentException>(() => Draft().SetPricingHeadings(new string?[4]));
        Assert.Throws<ArgumentException>(() => Draft().SetPricingHeadings([new string('h', 61), null, null, null, null]));
    }

    [Fact]
    public void OnlyARowThatCameFromTheRequestIsAMachine()
    {
        Assert.False(Row().IsMachine);
        Assert.True(QuoteItem.Row(Guid.NewGuid(), "Crane", null, "Crane", null, null, null, null, null, null).IsMachine);
        Assert.True(QuoteItem.Create(null, "Crane", 1, null, "Per Visit").IsMachine); // the earlier lines: everything but the man day
        Assert.False(QuoteItem.ManDay(1, null).IsMachine);
    }
}
