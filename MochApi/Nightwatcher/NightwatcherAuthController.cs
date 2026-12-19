using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using MochApi.Nightwatcher;

namespace MochApi.Controllers;

/// <summary>
/// Hidden mock authentication for the Nightwatcher frontend. Not linked from the mocker UI,
/// excluded from Swagger (ApiExplorerSettings) and test-only — see the README warning.
/// </summary>
[ApiController]
[Route("api/mock/nightwatcher/auth")]
[EnableCors("Nightwatcher")]
[ApiExplorerSettings(IgnoreApi = true)]
public class NightwatcherAuthController : ControllerBase
{
    private const string BearerPrefix = "Bearer ";

    private readonly NightwatcherAuthService _auth;

    public NightwatcherAuthController(NightwatcherAuthService auth)
    {
        _auth = auth;
    }

    /// <summary>POST /api/mock/nightwatcher/auth/login — exchanges test credentials for a bearer token.</summary>
    [HttpPost("login")]
    public IActionResult Login([FromBody] NightwatcherLoginRequest request)
    {
        var session = _auth.Login(request.Username, request.Password);
        if (session is null)
        {
            return Unauthorized(new { error = "Invalid username or password." });
        }

        return Ok(session);
    }

    /// <summary>GET /api/mock/nightwatcher/auth/me — returns the user for the supplied bearer token.</summary>
    [HttpGet("me")]
    public IActionResult Me()
    {
        var header = Request.Headers.Authorization.ToString();
        if (string.IsNullOrWhiteSpace(header))
        {
            return Unauthorized(new { error = "Missing Authorization header. Use: Authorization: Bearer <token>." });
        }

        if (!header.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return Unauthorized(new { error = "Invalid Authorization header. Use: Authorization: Bearer <token>." });
        }

        var token = header[BearerPrefix.Length..].Trim();
        if (token.Length == 0)
        {
            return Unauthorized(new { error = "Missing bearer token." });
        }

        var user = _auth.Validate(token);
        if (user is null)
        {
            return Unauthorized(new { error = "Invalid or expired token." });
        }

        return Ok(user);
    }
}
