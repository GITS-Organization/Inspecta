namespace Inspecta.Application.Interfaces;

/// <summary>
/// The company details printed in the signature of an email, and the logo that goes with them. <paramref name="MoreAddresses"/> are further
/// offices printed under the first address; <paramref name="Taglines"/> is the row of company values under the signature. Both are only set
/// for a company that has them (the built-in company); every other company prints none.
/// </summary>
public sealed record EmailBranding(
    string CompanyName,
    string Address,
    string Website,
    byte[]? LogoPng,
    IReadOnlyList<string>? MoreAddresses = null,
    IReadOnlyList<EmailTagline>? Taglines = null);

/// <summary>One value in the row under the signature: a symbol, its title and an optional motto printed under it.</summary>
public sealed record EmailTagline(string Symbol, string Title, string? Motto = null);

/// <summary>Where the signature of the emails gets the company's address, website and logo.</summary>
public interface IEmailBranding
{
    EmailBranding Get();
}
