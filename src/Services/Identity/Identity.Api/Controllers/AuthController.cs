using System.Net;
using Duende.IdentityModel.Client;
using Identity.Api.Auth;
using Identity.Api.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OAuthTokenResponse = Duende.IdentityModel.Client.TokenResponse;
using TokenResponse = Identity.Api.Contracts.TokenResponse;

namespace Identity.Api.Controllers;

/// <summary>JSON wrappers around the OAuth token endpoint, for clients that prefer not to speak OAuth forms.</summary>
[ApiController]
[AllowAnonymous]
[Route("api/v1/auth")]
[Produces("application/json")]
public sealed class AuthController(TokenEndpointClient tokenClient) : ControllerBase
{
    /// <summary>Signs in with tenant code, email and password. Returns an access token and a one-time refresh token.</summary>
    [HttpPost("login")]
    [ProducesResponseType<TokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken ct) =>
        ToResult(await tokenClient.PasswordAsync(request.TenantCode, request.Email, request.Password, ct));

    /// <summary>Exchanges a refresh token for new tokens. Each refresh token can be used only once.</summary>
    [HttpPost("refresh")]
    [ProducesResponseType<TokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Refresh(RefreshRequest request, CancellationToken ct) =>
        ToResult(await tokenClient.RefreshAsync(request.RefreshToken, ct));

    /// <summary>Revokes a refresh token. Access tokens stay valid until they expire.</summary>
    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Logout(LogoutRequest request, CancellationToken ct)
    {
        var response = await tokenClient.RevokeAsync(request.RefreshToken, ct);
        if (response.IsError && response.ErrorType != ResponseErrorType.Protocol)
        {
            throw new InvalidOperationException($"Token revocation failed: {response.Error}", response.Exception);
        }

        return NoContent();
    }

    private IActionResult ToResult(OAuthTokenResponse response)
    {
        if (!response.IsError)
        {
            return Ok(new TokenResponse(
                response.AccessToken!,
                response.TokenType!,
                response.ExpiresIn,
                response.RefreshToken,
                response.Scope));
        }

        if (response.HttpStatusCode == HttpStatusCode.TooManyRequests)
        {
            return StatusCode(StatusCodes.Status429TooManyRequests);
        }

        if (response.ErrorType != ResponseErrorType.Protocol)
        {
            throw new InvalidOperationException($"Token endpoint call failed: {response.Error}", response.Exception);
        }

        return Problem(
            statusCode: StatusCodes.Status400BadRequest,
            title: response.Error,
            detail: response.ErrorDescription);
    }
}
