using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Inspecta.Domain.Tests;

/// <summary>
/// In production the proxy (Caddy) reaches the API from a Docker network address, not loopback. If any trusted network or proxy
/// is left in the options, the middleware ignores X-Forwarded-For from Caddy and every caller looks like Caddy: one shared
/// sign-in lock and rate limit for everybody. The HTTP tests cannot see this (the test server has no remote address), so the
/// options themselves are checked here.
/// </summary>
public sealed class ForwardedHeadersOptionsTests(ApiHttpTests.Api api) : IClassFixture<ApiHttpTests.Api>
{
    [Fact]
    public void TheProxyIsTrustedFromAnyAddress()
    {
        var options = api.Services.GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value;

        Assert.Empty(options.KnownIPNetworks);
        Assert.Empty(options.KnownProxies);
        Assert.Equal(1, options.ForwardLimit);
    }
}
