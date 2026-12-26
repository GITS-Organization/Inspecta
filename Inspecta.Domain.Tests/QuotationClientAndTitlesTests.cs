using Inspecta.Application.Services;
using Inspecta.Domain.Entities;

namespace Inspecta.Domain.Tests;

/// <summary>The client's details on the cover, the subject and header title the coordinator types, and the limits of the signatories.</summary>
public sealed class QuotationClientAndTitlesTests
{
    private static Client ClientWith(string? address = null, string? location = null, params (string Name, string? Email, string? Phone, bool Primary)[] contacts)
    {
        var client = Client.Create("Delta Steel", location: location, address: address);
        client.ReplaceContacts(contacts.Select(contact => ClientContact.Create(client.Id, contact.Name, contact.Email, contact.Phone, contact.Primary)));
        return client;
    }

    // ---- The client's details ------------------------------------------------------------------------------------------------

    [Fact]
    public void TheCoverShowsTheDetailsOfTheContactTheOfferIsAddressedTo()
    {
        var client = ClientWith("Zone B3, 10th of Ramadan", "Sharqia",
            ("Eng. Ali", "ali@delta.example", "+20 100", true), ("Eng. Reem", "reem@delta.example", "+20 111", false));

        var details = QuotationContentService.ResolveClientDetails(client, " eng. reem ", "sender@x.example", "Someone", "Cairo");

        Assert.Equal("+20 111", details.Phone);
        Assert.Equal("reem@delta.example", details.Email);
        Assert.Equal("Zone B3, 10th of Ramadan", details.Address);
    }

    [Fact]
    public void AnOfferAddressedToNobodyUsesThePrimaryContact()
    {
        var client = ClientWith(null, null, ("Eng. Ali", "ali@delta.example", "+20 100", true), ("Eng. Reem", "reem@delta.example", "+20 111", false));

        var details = QuotationContentService.ResolveClientDetails(client, null, null, null, "Cairo");

        Assert.Equal("ali@delta.example", details.Email);
        Assert.Equal("+20 100", details.Phone);
    }

    [Fact]
    public void APersonWhoIsNotAContactNeverGetsAnotherContactsDetailsButTheSenderOfTheRequestKeepsTheirOwnEmail()
    {
        var client = ClientWith(null, null, ("Eng. Ali", "ali@delta.example", "+20 100", true));

        var stranger = QuotationContentService.ResolveClientDetails(client, "Eng. Mona", "mona@delta.example", "Eng. Mona", "Cairo");
        Assert.Equal("mona@delta.example", stranger.Email); // the request came by email from her
        Assert.Null(stranger.Phone);

        var someoneElse = QuotationContentService.ResolveClientDetails(client, "Eng. Mona", "ali@delta.example", "Eng. Ali", "Cairo");
        Assert.Null(someoneElse.Email); // the sender is not the person it is addressed to
        Assert.Null(someoneElse.Phone);
    }

    [Fact]
    public void TheAddressIsTheClientsAddressElseItsLocationElseTheRequestsAndAMissingClientLeavesTheRest()
    {
        Assert.Equal("Addr", QuotationContentService.ResolveClientDetails(ClientWith("Addr", "Loc"), null, null, null, "Req").Address);
        Assert.Equal("Loc", QuotationContentService.ResolveClientDetails(ClientWith(null, "Loc"), null, null, null, "Req").Address);
        Assert.Equal("Req", QuotationContentService.ResolveClientDetails(ClientWith(), null, null, null, "Req").Address);

        var none = QuotationContentService.ResolveClientDetails(null, "Eng. Reem", null, null, " ");
        Assert.Null(none.Address);
        Assert.Null(none.Email);
        Assert.Null(none.Phone);
    }

    // ---- The subject and the header title ---------------------------------------------------------------------------------

    private static Quote Draft() => Quote.Create(Guid.NewGuid(), 1, 0, DateTimeOffset.UtcNow.AddDays(14), Guid.NewGuid());

    [Fact]
    public void TheTitlesAreTrimmedKeptWhenLeftOutAndClearedWhenEmpty()
    {
        var quote = Draft();
        Assert.Null(quote.Subject);
        Assert.Null(quote.HeaderTitle);

        quote.SetTitles("  Lifting equipment inspection ", " Lifting ");
        Assert.Equal("Lifting equipment inspection", quote.Subject);
        Assert.Equal("Lifting", quote.HeaderTitle);

        quote.SetTitles(null, "Cranes");
        Assert.Equal("Lifting equipment inspection", quote.Subject);
        Assert.Equal("Cranes", quote.HeaderTitle);

        quote.SetTitles("", "   ");
        Assert.Null(quote.Subject);
        Assert.Null(quote.HeaderTitle);
    }

    [Fact]
    public void TheTitlesAreCheckedAndChangeNothingWhenTheyAreTooLong()
    {
        var quote = Draft();
        quote.SetTitles("Subject", "Header");

        Assert.Throws<ArgumentException>(() => quote.SetTitles(new string('s', Quote.MaxSubjectLength + 1), "New"));
        Assert.Throws<ArgumentException>(() => quote.SetTitles("New", new string('h', Quote.MaxHeaderTitleLength + 1)));
        Assert.Throws<ArgumentException>(() => quote.SetTitles("New\u0007", null));

        Assert.Equal("Subject", quote.Subject);
        Assert.Equal("Header", quote.HeaderTitle);
        quote.SetTitles(new string('s', Quote.MaxSubjectLength), new string('h', Quote.MaxHeaderTitleLength));
    }

    [Fact]
    public void ARevisionStartsWithTheCoverOfTheQuotationItReplacesAndASentQuotationCannotChangeIt()
    {
        var previous = Draft();
        previous.SetTitles("Subject", "Header");
        previous.SetClientDetails("+20 100", "reem@delta.example", "Zone B3");
        var revision = Draft();

        revision.CopyCoverFrom(previous);

        Assert.Equal("Subject", revision.Subject);
        Assert.Equal("Header", revision.HeaderTitle);
        Assert.Equal(("+20 100", "reem@delta.example", "Zone B3"), (revision.ClientPhone, revision.ClientEmail, revision.ClientAddress));

        var placeholder = Quote.CreateAccepted(Guid.NewGuid(), Guid.NewGuid(), "MD");
        Assert.Throws<InvalidOperationException>(() => placeholder.SetTitles("x", null));
        Assert.Throws<InvalidOperationException>(() => placeholder.SetClientDetails("x", null, null));
    }

    [Fact]
    public void TheClientsDetailsAreTypedSeparatelyOnOneOrMoreLinesAndAnEmptyBoxClearsOne()
    {
        var quote = Draft();

        quote.SetClientDetails(" +20 100 \r\n\r\n +20 111 ", "reem@delta.example", null);
        Assert.Equal(("+20 100\n+20 111", "reem@delta.example", null), (quote.ClientPhone, quote.ClientEmail, quote.ClientAddress));

        quote.SetClientDetails(null, "  ", "Zone B3");
        Assert.Equal(("+20 100\n+20 111", null, "Zone B3"), (quote.ClientPhone, quote.ClientEmail, quote.ClientAddress));
    }

    [Fact]
    public void ABadClientDetailIsRefusedAndChangesNothing()
    {
        var quote = Draft();
        quote.SetClientDetails("+20 100", null, null);

        Assert.Throws<ArgumentException>(() => quote.SetClientDetails("+20 111", null, new string('a', Quote.MaxClientDetailLength + 1)));

        Assert.Equal("+20 100", quote.ClientPhone);
        quote.SetClientDetails(null, null, "Zone B3,\tGate 4"); // a tab, which an address pasted into the client's record may have
        Assert.Equal("Zone B3, Gate 4", quote.ClientAddress);
        quote.SetClientDetails(null, null, new string('a', Quote.MaxClientDetailLength));
    }

    // ---- The signatories ------------------------------------------------------------------------------------------------------

    [Fact]
    public void SignatoriesStayUnsetUntilSavedAndAnOmittedListNeverClearsThem()
    {
        var row = CompanyQuotationContent.Create(Guid.NewGuid());
        Assert.Null(row.Signatories);

        row.Replace([], [], null, null);
        Assert.Null(row.Signatories); // a save without the field does not set them

        row.Replace([], [], null, null, signatories: [new QuotationContentSignatory(" Sara ", " CEO ", null, " sara@x.example ")]);
        var saved = Assert.Single(row.Signatories!);
        Assert.Equal(("Sara", "CEO", "sara@x.example"), (saved.Name, saved.Title, saved.Email));

        row.Replace([], [], null, null);
        Assert.Single(row.Signatories!);

        row.Replace([], [], null, null, signatories: []);
        Assert.NotNull(row.Signatories);
        Assert.Empty(row.Signatories!);
    }

    [Fact]
    public void ABadSignatoryIsRefusedAndNothingIsSaved()
    {
        var row = CompanyQuotationContent.Create(Guid.NewGuid());
        row.Replace([], [], null, null, signatories: [new QuotationContentSignatory("Keep")]);

        Assert.Throws<ArgumentException>(() => row.Replace([], [], null, null, signatories: [new QuotationContentSignatory("A"), new QuotationContentSignatory("B"), new QuotationContentSignatory("C")]));
        Assert.Throws<ArgumentException>(() => row.Replace([], [], null, null, signatories: [new QuotationContentSignatory(null)]));
        Assert.Throws<ArgumentException>(() => row.Replace([], [], null, null, signatories: [new QuotationContentSignatory(new string('n', CompanyQuotationContent.MaxSignatoryName + 1))]));
        Assert.Throws<ArgumentException>(() => row.Replace([], [], null, null, signatories: [new QuotationContentSignatory("A", Email: "nope")]));

        Assert.Equal("Keep", Assert.Single(row.Signatories!).Name);
    }
}
