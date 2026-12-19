namespace MochApi.Nightwatcher;

/// <summary>
/// Body of <c>POST /api/mock/nightwatcher/auth/login</c>. Properties are nullable so that a
/// missing or empty field is treated as wrong credentials (401) instead of a model-binding error.
/// </summary>
public sealed record NightwatcherLoginRequest(string? Username, string? Password);

/// <summary>Successful login response.</summary>
public sealed record NightwatcherLoginResponse(
    string Token,
    string Username,
    string Role,
    DateTime ExpiresAt);

/// <summary>Current user returned by <c>GET /api/mock/nightwatcher/auth/me</c>.</summary>
public sealed record NightwatcherUserInfo(
    string Username,
    string Role,
    DateTime ExpiresAt);
