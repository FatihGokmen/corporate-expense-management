using System.ComponentModel.DataAnnotations;

namespace Identity.Api.Contracts;

public sealed record LoginRequest(
    [Required, MaxLength(50)] string TenantCode,
    [Required, MaxLength(256)] string Email,
    [Required, MaxLength(128)] string Password);

public sealed record RefreshRequest([Required, MaxLength(512)] string RefreshToken);

public sealed record LogoutRequest([Required, MaxLength(512)] string RefreshToken);

public sealed record TokenResponse(
    string AccessToken,
    string TokenType,
    int ExpiresIn,
    string? RefreshToken,
    string? Scope);
