using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Inspecta.Application.Certificates;
using Inspecta.Domain.Entities;
using Inspecta.Domain.Enums;

namespace Inspecta.Domain.Tests;

/// <summary>The free pricing table and the man day draft as a browser uses them, over HTTP.</summary>
public sealed class QuotationTableHttpTests : IClassFixture<ApiHttpTests.Api>
{
    private static int caller = 10;
    private static int sequence;
    private readonly ApiHttpTests.Api api;

    public QuotationTableHttpTests(ApiHttpTests.Api api)
    {
        this.api = api;
        api.EnsureSeeded();
    }

    private async Task<HttpClient> SignIn(string email)
    {
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", "10.78.1." + Interlocked.Increment(ref caller));
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = ApiHttpTests.Password });
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", json.RootElement.GetProperty("accessToken").GetString()!);
        return client;
    }

    private AppUser NewUser(UserRole role, Guid company) => api.AddUser($"table-{role}-{Interlocked.Increment(ref sequence)}@example.com".ToLowerInvariant(), role, company);

    private static async Task<JsonElement> Ok(Task<HttpResponseMessage> call)
    {
        var response = await call;
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{response.RequestMessage!.Method} {response.RequestMessage.RequestUri}: {(int)response.StatusCode} {body}");
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    private static StringContent Body(string json) => new(json, Encoding.UTF8, "application/json");

    private async Task<(HttpClient Client, string Quote)> MachineDraft()
    {
        var coordinator = NewUser(UserRole.Coordinator, api.ManagerA);
        var request = InspectionRequest.Create("Table client", "Cairo", null, [RequestItem.Create("Forklift Truck", 1)], coordinator.Id, managerId: api.ManagerA);
        api.SeedAs(db => db.Requests.Add(request));
        var client = await SignIn(coordinator.Email);
        var quote = await Ok(client.PostAsJsonAsync($"/api/v1/requests/{request.Id}/quotes", new { }));
        return (client, $"/api/v1/requests/{request.Id}/quotes/{quote.GetProperty("id").GetString()}");
    }

    [Fact]
    public async Task TheTableABrowserSendsIsSavedAndReadBack()
    {
        var (client, path) = await MachineDraft();

        await Ok(client.PutAsync(path, Body("""
            {
              "proposalNumber": "HTTP-TABLE-1",
              "scopeOfWork": ["Inspection of lifting equipment"],
              "table": {
                "headings": ["No.", "Item", "Unit", "Days", "Rate"],
                "currency": "USD",
                "rows": [
                  { "description": "Man day for lifting", "unit": "Day", "quantity": "٣", "unitPricePiastres": 450000 },
                  { "description": "Transportation", "amountPiastres": 150000 },
                  { "description": "Certificates", "amountText": "Included" }
                ]
              }
            }
            """)));
        var read = await Ok(client.GetAsync(path));

        var table = read.GetProperty("table");
        Assert.True(table.GetProperty("isSaved").GetBoolean());
        Assert.Equal(["No.", "Item", "Unit", "Days", "Rate"], table.GetProperty("headings").EnumerateArray().Select(value => value.GetString()!));
        Assert.Equal([1_350_000L, 150_000L, 0L], table.GetProperty("rows").EnumerateArray().Select(row => row.GetProperty("totalPiastres").GetInt64()));
        Assert.Equal("Included", table.GetProperty("rows")[2].GetProperty("amountText").GetString());
        Assert.Equal(("USD", 1_500_000L), (read.GetProperty("currency").GetString(), read.GetProperty("amountPiastres").GetInt64()));
        var pdf = await client.GetAsync($"{path}/pdf");
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
    }

    [Fact]
    public async Task AWrongTableIsRefusedWithItsReason()
    {
        var (client, path) = await MachineDraft();
        var many = string.Join(",", Enumerable.Repeat("""{ "description": "Row", "amountPiastres": 1 }""", 101));

        foreach (var (body, reason) in new[]
                 {
                     ("{ }", "pricing table"),
                     ($$"""{ "table": { "rows": [{{many}}] } }""", "at most 100 rows"),
                     ("""{ "table": { "currency": "XYZ", "rows": [{ "description": "Row", "amountPiastres": 1 }] } }""", "currency"),
                     ("""{ "table": { "rows": [{ "description": "Row", "amountPiastres": -5 }] } }""", "Row 1")
                 })
        {
            var response = await client.PutAsync(path, Body(body));
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains(reason, await response.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task AnotherCompanyCannotReadOrSaveTheTable()
    {
        var (_, path) = await MachineDraft();
        var other = await SignIn(NewUser(UserRole.Coordinator, api.ManagerB).Email);

        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PutAsync(path, Body("""{ "table": { "rows": [{ "description": "Row", "amountPiastres": 1 }] } }"""))).StatusCode);
    }

    [Fact]
    public async Task AManDayGoesFromItsDraftToItsInvoiceWhileTheJobRuns()
    {
        var coordinatorUser = NewUser(UserRole.Coordinator, api.ManagerA);
        var inspectorUser = NewUser(UserRole.Inspector, api.ManagerA);
        var company = Client.Create($"Man day client {Guid.NewGuid():N}", location: "Cairo", managerId: api.ManagerA);
        api.SeedAs(db => db.Clients.Add(company));
        var (coordinator, inspector, manager) = (await SignIn(coordinatorUser.Email), await SignIn(inspectorUser.Email), await SignIn("manager-a@example.com"));

        var manDay = await Ok(coordinator.PostAsJsonAsync("/api/v1/requests/man-day", new
        {
            clientId = company.Id, inspectorId = inspectorUser.Id, scheduledAt = DateTimeOffset.UtcNow.AddDays(1), prepareQuotation = true
        }));
        var request = manDay.GetProperty("id").GetString();
        var job = $"/api/v1/quotation-queue/{request}";
        var draft = Assert.Single((await Ok(coordinator.GetAsync($"/api/v1/requests/{request}/quotes"))).EnumerateArray(), quote => quote.GetProperty("canEdit").GetBoolean());
        var path = $"/api/v1/requests/{request}/quotes/{draft.GetProperty("id").GetString()}";

        // The price below is a number that appears nowhere else, in every form an answer could carry it.
        async Task TheInspectorSeesNoPrice()
        {
            foreach (var screen in new[] { "/api/v1/quotations", "/api/v1/quotation-queue", $"{job}/machines", $"/api/v1/requests/{request}" })
            {
                var answer = await inspector.GetAsync(screen);
                var text = await answer.Content.ReadAsStringAsync();
                Assert.True(answer.IsSuccessStatusCode, $"{screen}: {(int)answer.StatusCode} {text}");
                Assert.DoesNotContain("77131", text);
                Assert.DoesNotContain("77,131", text);
            }

            Assert.False((await inspector.GetAsync(path)).IsSuccessStatusCode);
        }

        await TheInspectorSeesNoPrice();
        await Ok(inspector.PostAsync($"{job}/start-inspection", null));
        foreach (var serial in new[] { "FK-1", "FK-2" })
            await Ok(inspector.PostAsJsonAsync($"{job}/machines", new { name = "Forklift Truck", serialNumber = serial }));
        var opened = await Ok(coordinator.GetAsync(path));
        Assert.Equal(2, opened.GetProperty("machinesToAdd").GetArrayLength());

        await Ok(coordinator.PutAsJsonAsync(path, new
        {
            proposalNumber = "HTTP-MANDAY-1", scopeOfWork = new[] { "One day on site" },
            table = new { rows = new[] { new { description = "Man day (inspector)", quantity = "1", unitPricePiastres = 7_713_100 } } }
        }));
        await TheInspectorSeesNoPrice();

        foreach (var machine in (await Ok(inspector.GetAsync($"{job}/machines"))).GetProperty("machines").EnumerateArray())
        {
            var item = machine.GetProperty("requestItemId").GetString();
            var template = CertificateTemplateCatalog.Find(machine.GetProperty("templateKey").GetString()!)!;
            await Ok(inspector.PutAsJsonAsync($"{job}/machines/{item}", new
            {
                checklist = template.ChecklistPaths.ToDictionary(value => value, _ => new { value = "yes" }),
                answers = new Dictionary<string, bool>
                {
                    ["firstExamination"] = false, ["within12Months"] = true, ["examinationScheme"] = true,
                    ["exceptionalCircumstances"] = false, ["existingDanger"] = false, ["futureDanger"] = false
                },
                dates = new Dictionary<string, string> { ["examination"] = "2026-11-05", ["nextExamination"] = "2027-11-05" },
                result = "satisfactory"
            }));
            await Ok(inspector.PostAsync($"{job}/machines/{item}/submit", null));
        }

        var waiting = Assert.Single((await Ok(coordinator.GetAsync("/api/v1/quotations?workDoneNotSent=true"))).EnumerateArray());
        Assert.Equal(draft.GetProperty("id").GetString(), waiting.GetProperty("id").GetString());
        await Ok(manager.PostAsync($"{job}/approve-all", null));
        var preview = await Ok(coordinator.GetAsync($"{job}/deliver-to-client/preview"));
        Assert.Equal("The quotation of this man day was not sent yet.", Assert.Single(preview.GetProperty("warnings").EnumerateArray()).GetString());
        await Ok(coordinator.PostAsJsonAsync($"{job}/deliver-to-client/manual", new { deliveredTo = "Reception" }));

        var sent = await Ok(coordinator.PostAsJsonAsync($"{path}/send", new { }));
        Assert.NotEqual(JsonValueKind.Null, sent.GetProperty("sentAt").ValueKind);
        await TheInspectorSeesNoPrice();
        await Ok(coordinator.PostAsJsonAsync($"{path}/decision", new { decision = "accepted" }));
        await TheInspectorSeesNoPrice();

        var after = await Ok(coordinator.GetAsync($"/api/v1/requests/{request}"));
        Assert.Equal("sent_to_client", after.GetProperty("status").GetString());
        var invoices = await Ok(coordinator.GetAsync($"/api/v1/invoices?q={Uri.EscapeDataString(company.Name)}"));
        Assert.Contains("7713100", invoices.GetRawText());
        api.SeedAs(db => Assert.Equal(7_713_100, Assert.Single(db.Invoices, invoice => invoice.RequestId == Guid.Parse(request!)).AmountPiastres));
        var queued = Assert.Single((await Ok(coordinator.GetAsync("/api/v1/quotation-queue"))).EnumerateArray());
        Assert.Equal(draft.GetProperty("id").GetString(), queued.GetProperty("id").GetString());
    }
}
