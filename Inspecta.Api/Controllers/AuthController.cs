using System.IdentityModel.Tokens.Jwt;
using Inspecta.Application.Contracts.Auth;
using Inspecta.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Inspecta.Api.Controllers;

/// <summary>Authenticate users and manage access-token sessions.</summary>
[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController(IAuthService authService, ICertificateSignatureService signatures) : ControllerBase
{
    public const string LoginRateLimitPolicy = "auth-login";
    public const string RefreshRateLimitPolicy = "auth-refresh";

    /// <summary>Authenticate with email and password and return access and refresh tokens.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(LoginRateLimitPolicy)]
    [ProducesResponseType<AuthResult>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<AuthResult>> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        var result = await authService.LoginAsync(request, cancellationToken, HttpContext.Connection.RemoteIpAddress?.ToString());
        return Ok(result);
    }

    /// <summary>Rotate an active refresh token and issue a new access-token pair.</summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting(RefreshRateLimitPolicy)]
    [ProducesResponseType<AuthResult>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthResult>> Refresh(RefreshTokenRequest request, CancellationToken cancellationToken)
    {
        var result = await authService.RefreshTokenAsync(request, cancellationToken);
        return Ok(result);
    }

    /// <summary>Return the currently authenticated user's profile.</summary>
    [Authorize]
    [HttpGet("me")]
    [ProducesResponseType<AuthUserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthUserResponse>> GetCurrentUser(CancellationToken cancellationToken)
    {
        var subject = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        if (!Guid.TryParse(subject, out var userId))
        {
            return Unauthorized();
        }

        var user = await authService.GetUserAsync(userId, cancellationToken);
        return user is null ? NotFound() : Ok(user);
    }

    /// <summary>Change the signed-in user's own password.</summary>
    /// <remarks>
    /// Needs the current password. Send <c>refreshToken</c> (the one this device holds) to stay signed in here while every other device is signed out;
    /// leave it out and every device is signed out. A wrong current password is <c>400 current_password_incorrect</c> (never 401), repeated wrong guesses
    /// end in <c>429 too_many_attempts</c>, a weak new password is <c>400 password_policy_failed</c> and the same password again is <c>400 password_unchanged</c>.
    /// </remarks>
    [Authorize]
    [HttpPost("change-my-password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ChangeMyPassword([FromBody] ChangeMyPasswordRequest request, CancellationToken cancellationToken)
    {
        var subject = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        if (!Guid.TryParse(subject, out var userId))
        {
            return Unauthorized();
        }

        await authService.ChangeMyPasswordAsync(userId, request, cancellationToken);
        return NoContent();
    }

    /// <summary>Set the signed-in user's own job title and phone, printed under their name in the cover letter of the quotations they prepare.</summary>
    /// <remarks>
    /// Any signed-in user. An empty value clears it (no title prints "Coordinator", no phone prints no phone line). The email printed there is the sign-in email.
    /// Too long (title over 100, phone over 40 characters) is <c>400 bad_request</c>. Only quotations sent afterwards use the new values; drafts show them at once.
    /// </remarks>
    [Authorize]
    [HttpPut("me/signature")]
    [ProducesResponseType<AuthUserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<AuthUserResponse>> UpdateMySignature([FromBody] UpdateMySignatureRequest request, CancellationToken cancellationToken)
    {
        var subject = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        if (!Guid.TryParse(subject, out var userId))
        {
            return Unauthorized();
        }

        return Ok(await authService.UpdateMySignatureAsync(userId, request, cancellationToken));
    }

    /// <summary>The signature the signed-in user puts on certificates.</summary>
    [Authorize]
    [HttpGet("me/certificate-signature")]
    [ProducesResponseType<CertificateSignatureResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<CertificateSignatureResponse>> GetMyCertificateSignature(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var userId)) return Unauthorized();
        return Ok(await signatures.GetAsync(userId, cancellationToken));
    }

    /// <summary>Save the signature the signed-in user puts on certificates: drawn strokes or an uploaded picture.</summary>
    /// <remarks>
    /// Any signed-in user. An inspector's signature is printed on the certificates they send to review; a technical manager's on the ones they
    /// approve. Send <c>strokes</c> or <c>imageBase64</c> (PNG or JPEG, at most 300 KB), not both; sending neither removes the signature.
    /// Certificates already approved keep the signature they were issued with.
    /// </remarks>
    [Authorize]
    [HttpPut("me/certificate-signature")]
    [ProducesResponseType<CertificateSignatureResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<CertificateSignatureResponse>> SaveMyCertificateSignature(
        [FromBody] SaveCertificateSignatureRequest request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var userId)) return Unauthorized();
        return Ok(await signatures.SaveAsync(userId, request, cancellationToken));
    }

    /// <summary>Revoke the supplied refresh token or all refresh tokens for the current user.</summary>
    [Authorize]
    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout([FromBody] RefreshTokenRequest? request, CancellationToken cancellationToken)
    {
        var subject = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        if (!Guid.TryParse(subject, out var userId))
        {
            return Unauthorized();
        }

        await authService.LogoutAsync(userId, request?.RefreshToken, cancellationToken);
        return NoContent();
    }
}
