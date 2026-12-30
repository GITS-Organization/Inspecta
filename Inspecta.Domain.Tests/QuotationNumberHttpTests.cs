using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Inspecta.Domain.Entities;
using Inspecta.Domain.Enums;

namespace Inspecta.Domain.Tests;

/// <summary>
/// Quotation numbers over HTTP: a coordinator is offered the next number and sees the last ones of the company, and the same number is never
/// used by two requests of one company.
/// </summary>
public sealed class QuotationNumberHttpTests : IClassFixture<ApiHttpTests.Api>
{
    private const string FormatPath = "/api/v1/company/quotation-number-format";
    private static int caller = 10;
    private static int sequence;
    private readonly ApiHttpTests.Api api;

    public QuotationNumberHttpTests(ApiHttpTests.Api api)
    {
        this.api = api;
        api.EnsureSeeded();
    }

    private async Task<HttpClient> SignIn(string email)
    {
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", "10.77.1." + Interlocked.Increment(ref caller));
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = ApiHttpTests.Password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", json.RootElement.GetProperty("accessToken").GetString()!);
        return client;
    }

    private sealed record Draft(HttpClient Client, AppUser Coordinator, Guid RequestId, Guid QuoteId, Guid ItemId)
    {
        public string Quotes => $"/api/v1/requests/{RequestId}/quotes";

        public Task<HttpResponseMessage> Save(string? number, bool? suggested = null) => Client.PutAsJsonAsync($"{Quotes}/{QuoteId}", new
        {
            items = new[] { new { requestItemId = ItemId, unitPricePiastres = 100_000 } },
            proposalNumber = number,
            proposalNumberIsSuggested = suggested
        });

        public async Task<JsonElement> Saved(string? number, bool? suggested = null)
        {
            var response = await Save(number, suggested);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return await response.Content.ReadFromJsonAsync<JsonElement>();
        }

        public async Task<JsonElement> Numbers()
        {
            var response = await Client.GetAsync($"{Quotes}/numbers");
            Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
            return await response.Content.ReadFromJsonAsync<JsonElement>();
        }

        public async Task<JsonElement> Check(string number)
        {
            var response = await Client.GetAsync($"{Quotes}/numbers/check?number={Uri.EscapeDataString(number)}");
            Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
            return await response.Content.ReadFromJsonAsync<JsonElement>();
        }
    }

    private AppUser NewCompany()
    {
        var company = Company.Create($"Numbers company {Interlocked.Increment(ref sequence)}");
        api.SeedAs(db => db.Companies.Add(company));
        return api.AddUser($"numbers-manager-{sequence}-{Guid.NewGuid():N}@example.com", UserRole.TechnicalManager, company.Id);
    }

    private async Task<Draft> NewDraft(Guid companyId, Draft? sameCoordinator = null)
    {
        var coordinator = sameCoordinator?.Coordinator ?? api.AddUser($"numbers-{Guid.NewGuid():N}@example.com", UserRole.Coordinator, companyId);
        var item = RequestItem.Create("Mobile crane", 1);
        var request = InspectionRequest.Create("Secret Client Ltd", "Cairo", null, [item], coordinator.Id, managerId: companyId);
        request.TransitionTo(JobStatus.QuoteDraft, coordinator.Id);
        var quote = Quote.Create(request.Id, 1, 0, DateTimeOffset.UtcNow.AddDays(14), coordinator.Id);
        api.SeedAs(db =>
        {
            db.Requests.Add(request);
            db.Quotes.Add(quote);
        });
        return new Draft(sameCoordinator?.Client ?? await SignIn(coordinator.Email), coordinator, request.Id, quote.Id, item.Id);
    }

    private async Task SetFormat(AppUser manager, string pattern = "INT/{number}/{year} rev01", int startAt = 614, bool restarts = false)
    {
        var response = await (await SignIn(manager.Email)).PutAsJsonAsync(FormatPath, new { pattern, startAt, restartsEachYear = restarts });
        Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
    }

    private static string Number(int number) => $"INT/{number}/{Inspecta.Application.Services.InvoiceCalendar.Today().Year}";

    [Fact]
    public async Task ANumberAColleagueUsedIsRefusedAndNothingIsSaved()
    {
        var manager = NewCompany();
        var first = await NewDraft(manager.ManagerId!.Value);
        var second = await NewDraft(manager.ManagerId!.Value);
        await first.Saved("INT/55 rev01");

        var refused = await second.Save(" int/55 REV03");

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        var problem = await refused.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("quotation_number_taken", problem.GetProperty("code").GetString());
        Assert.Contains("INT/55", problem.GetProperty("detail").GetString());
        Assert.Contains(first.Coordinator.FullName, problem.GetProperty("detail").GetString());
        var quote = await second.Client.GetFromJsonAsync<JsonElement>($"{second.Quotes}/{second.QuoteId}");
        Assert.Equal("", quote.GetProperty("proposalNumber").GetString());
        Assert.Equal(0, quote.GetProperty("amountPiastres").GetInt64());
    }

    [Fact]
    public async Task AnotherCompanyMayUseTheSameNumber()
    {
        var one = await NewDraft(NewCompany().ManagerId!.Value);
        var other = await NewDraft(NewCompany().ManagerId!.Value);

        await one.Saved("INT/55");

        Assert.Equal("INT/55", (await other.Saved("INT/55")).GetProperty("proposalNumber").GetString());
    }

    [Fact]
    public async Task ARequestKeepsItsOwnNumberWhenItIsSavedAgainOrRevised()
    {
        var draft = await NewDraft(NewCompany().ManagerId!.Value);
        await draft.Saved("INT/55 rev01");

        await draft.Saved("INT/55 rev01");
        await draft.Saved(null);

        Assert.Equal("INT/55 rev02", (await draft.Saved("INT/55 rev02")).GetProperty("proposalNumber").GetString());
        Assert.True((await draft.Check("INT/55")).GetProperty("available").GetBoolean());
    }

    [Fact]
    public async Task ANumberLeftBeforeSendingIsFreeAgain()
    {
        var company = NewCompany().ManagerId!.Value;
        var first = await NewDraft(company);
        var second = await NewDraft(company);
        await first.Saved("INT/900");
        await first.Saved("INT/90");

        await second.Saved("INT/900");

        Assert.Equal(HttpStatusCode.Conflict, (await second.Save("INT/90")).StatusCode);
    }

    [Fact]
    public async Task WithoutAFormatThereIsNoSuggestionButTheLastNumbersAreShown()
    {
        var company = NewCompany().ManagerId!.Value;
        var first = await NewDraft(company);
        var second = await NewDraft(company);
        await first.Saved("INT/55 rev01");

        var numbers = await second.Numbers();

        Assert.Equal(JsonValueKind.Null, numbers.GetProperty("suggested").ValueKind);
        Assert.Equal("INT/55", numbers.GetProperty("last").GetProperty("number").GetString());
        Assert.Equal(first.Coordinator.FullName, numbers.GetProperty("last").GetProperty("takenBy").GetString());
    }

    [Fact]
    public async Task TheNextNumberAndTheLastTenOfTheCompanyAreOfferedWithoutTheClientOrThePrice()
    {
        var manager = NewCompany();
        await SetFormat(manager);
        var draft = await NewDraft(manager.ManagerId!.Value);
        for (var number = 614; number < 626; number++)
        {
            draft = await NewDraft(manager.ManagerId!.Value, draft);
            await draft.Saved($"{Number(number)} rev01");
        }
        await draft.Saved("465465465");
        var colleague = await NewDraft(manager.ManagerId!.Value);

        var numbers = await colleague.Numbers();

        // 625 was left for 465465465 and is free again.
        Assert.Equal($"{Number(625)} rev01", numbers.GetProperty("suggested").GetString());
        Assert.Equal(Number(624), numbers.GetProperty("last").GetProperty("number").GetString());
        var recent = numbers.GetProperty("recent").EnumerateArray().ToArray();
        Assert.Equal(10, recent.Length);
        Assert.Equal("465465465", recent[0].GetProperty("number").GetString());
        Assert.Equal(["number", "takenAt", "takenBy"], recent[0].EnumerateObject().Select(property => property.Name).Order());
        Assert.DoesNotContain("Secret Client", numbers.ToString());
    }

    [Fact]
    public async Task CheckingANumberSaysWhoUsedItAndWhatIsFree()
    {
        var manager = NewCompany();
        await SetFormat(manager);
        var first = await NewDraft(manager.ManagerId!.Value);
        var second = await NewDraft(manager.ManagerId!.Value);
        await first.Saved($"{Number(614)} rev01");

        var taken = await second.Check(Number(614));
        var free = await second.Check(Number(700));

        Assert.False(taken.GetProperty("available").GetBoolean());
        Assert.Equal(first.Coordinator.FullName, taken.GetProperty("takenBy").GetString());
        Assert.Equal($"{Number(615)} rev01", taken.GetProperty("suggested").GetString());
        Assert.True(free.GetProperty("available").GetBoolean());
        Assert.Equal(HttpStatusCode.BadRequest, (await second.Client.GetAsync($"{second.Quotes}/numbers/check?number=%20")).StatusCode);
    }

    [Fact]
    public async Task ASuggestedNumberSomeoneTookMeanwhileBecomesTheNextOneAndSaysSo()
    {
        var manager = NewCompany();
        await SetFormat(manager);
        var first = await NewDraft(manager.ManagerId!.Value);
        var second = await NewDraft(manager.ManagerId!.Value);
        var seenByBoth = (await first.Numbers()).GetProperty("suggested").GetString();
        Assert.Equal(seenByBoth, (await second.Numbers()).GetProperty("suggested").GetString());

        var one = await first.Saved(seenByBoth, suggested: true);
        var two = await second.Saved(seenByBoth, suggested: true);

        Assert.Equal($"{Number(614)} rev01", one.GetProperty("proposalNumber").GetString());
        Assert.Equal(JsonValueKind.Null, one.GetProperty("proposalNumberReplaced").ValueKind);
        Assert.Equal($"{Number(615)} rev01", two.GetProperty("proposalNumber").GetString());
        Assert.Equal($"{Number(614)} rev01", two.GetProperty("proposalNumberReplaced").GetString());
        // Typed by hand the same number is refused, and the free one is named.
        var third = await NewDraft(manager.ManagerId!.Value);
        var refused = await third.Save(seenByBoth);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains($"{Number(616)} rev01", await refused.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task TheEmailPreviewOfAnOldDraftWithATakenNumberSaysItCannotBeSent()
    {
        var company = NewCompany().ManagerId!.Value;
        var first = await NewDraft(company);
        var old = await NewDraft(company);
        await old.Saved("INT/55");
        // As before numbers were registered: the draft has the number, the other request owns it.
        api.SeedAs(db => db.TakenQuotationNumbers.RemoveRange(db.TakenQuotationNumbers.Where(item => item.RequestId == old.RequestId).ToList()));
        await first.Saved("INT/55 rev01");

        var preview = await old.Client.GetFromJsonAsync<JsonElement>($"{old.Quotes}/{old.QuoteId}/email?action=send");

        Assert.Contains("INT/55", preview.GetProperty("blockers").ToString());
        Assert.Contains(first.Coordinator.FullName, preview.GetProperty("blockers").ToString());
    }

    [Fact]
    public async Task OpeningTheBoxReservesNothing()
    {
        var manager = NewCompany();
        await SetFormat(manager);
        var first = await NewDraft(manager.ManagerId!.Value);
        await first.Numbers();
        await first.Saved(null);

        Assert.Equal($"{Number(614)} rev01", (await first.Numbers()).GetProperty("suggested").GetString());
    }

    [Fact]
    public async Task AFormatSetLaterCountsTheNumbersThatWereTypedBefore()
    {
        var manager = NewCompany();
        var first = await NewDraft(manager.ManagerId!.Value);
        await first.Saved($"{Number(614)} rev01");
        await SetFormat(manager);

        Assert.Equal($"{Number(615)} rev01", (await first.Numbers()).GetProperty("suggested").GetString());
    }

    [Fact]
    public async Task TheFormatIsReadAndSavedByTheManagerAndACoordinatorCannot()
    {
        var manager = NewCompany();
        var client = await SignIn(manager.Email);
        var empty = await client.GetFromJsonAsync<JsonElement>(FormatPath);
        Assert.Equal(JsonValueKind.Null, empty.GetProperty("pattern").ValueKind);

        await SetFormat(manager, "INT/{number}/{year}", 5, restarts: true);

        var saved = await client.GetFromJsonAsync<JsonElement>(FormatPath);
        Assert.Equal("INT/{number}/{year}", saved.GetProperty("pattern").GetString());
        Assert.Equal(5, saved.GetProperty("startAt").GetInt32());
        Assert.True(saved.GetProperty("restartsEachYear").GetBoolean());
        Assert.Equal(Number(5), saved.GetProperty("next").GetString());
        var bad = await client.PutAsJsonAsync(FormatPath, new { pattern = "INT", startAt = 1 });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);

        var coordinator = await NewDraft(manager.ManagerId!.Value);
        Assert.Equal(HttpStatusCode.Forbidden, (await coordinator.Client.GetAsync(FormatPath)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await coordinator.Client.PutAsJsonAsync(FormatPath, new { pattern = "{number}", startAt = 1 })).StatusCode);
    }

    [Fact]
    public async Task ACoordinatorOnlyAsksForTheirOwnRequest()
    {
        var company = NewCompany().ManagerId!.Value;
        var mine = await NewDraft(company);
        var colleague = await NewDraft(company);
        var stranger = await NewDraft(NewCompany().ManagerId!.Value);

        foreach (var other in new[] { colleague, stranger })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await other.Client.GetAsync($"{mine.Quotes}/numbers")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await other.Client.GetAsync($"{mine.Quotes}/numbers/check?number=1")).StatusCode);
        }
    }
}
