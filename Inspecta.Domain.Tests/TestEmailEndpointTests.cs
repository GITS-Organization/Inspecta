using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Inspecta.Domain.Enums;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Inspecta.Domain.Tests;

/// <summary><c>POST /emails/send-test</c> makes up a client's email: a helper for development, closed on the live server.</summary>
public sealed class TestEmailEndpointTests : IClassFixture<ApiHttpTests.Api>
{
    private readonly ApiHttpTests.Api api;

    public TestEmailEndpointTests(ApiHttpTests.Api api)
    {
        this.api = api;
        api.EnsureSeeded();
    }

    [Theory]
    [InlineData("Production", HttpStatusCode.NotFound, 0)]
    [InlineData("Testing", HttpStatusCode.Created, 1)]
    public async Task AMadeUpClientEmailCanOnlyBeCreatedOffTheLiveServer(string environment, HttpStatusCode expected, int requests)
    {
        var coordinator = api.AddUser($"send-test-{environment.ToLowerInvariant()}@example.com", UserRole.Coordinator, api.ManagerA);
        using var host = api.WithWebHostBuilder(builder => builder.UseEnvironment(environment));
        var client = await SignedIn(host, coordinator.Email, environment == "Production" ? "10.99.12.1" : "10.99.12.2");

        var response = await client.PostAsJsonAsync("/api/v1/emails/send-test", new
        {
            clientName = "Made Up Ltd", location = "Cairo", contactEmail = "client@made-up.example", machineModel = "Crane",
            issueDescription = "Annual inspection"
        });

        Assert.Equal(expected, response.StatusCode);
        var stored = 0;
        api.SeedAs(db => stored = db.Requests.Count(request => request.CoordinatorId == coordinator.Id));
        Assert.Equal(requests, stored);
    }

    private static async Task<HttpClient> SignedIn(WebApplicationFactory<Program> host, string email, string address)
    {
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", address);
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = ApiHttpTests.Password });
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", json.RootElement.GetProperty("accessToken").GetString()!);
        return client;
    }
}
