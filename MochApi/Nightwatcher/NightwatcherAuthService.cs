using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace MochApi.Nightwatcher;

/// <summary>
/// In-memory mock authentication for the Nightwatcher frontend. Deliberately simple:
/// two fixed test users, opaque random tokens kept in memory, and a fixed 8-hour lifetime.
/// This is NOT real security — tokens are not signed, everything is lost on restart, and the
/// test passwords are documented in the README. Use it only while developing against the mock.
/// </summary>
public sealed class NightwatcherAuthService
{
    public static readonly TimeSpan TokenLifetime = TimeSpan.FromHours(8);

    private static readonly FixedUser[] Users =
    {
        new("admin", "admin123", "admin"),
        new("viewer", "viewer123", "viewer"),
    };

    private readonly ConcurrentDictionary<string, Session> _sessions = new(StringComparer.Ordinal);
    private readonly TimeProvider _time;

    public NightwatcherAuthService(TimeProvider time)
    {
        _time = time;
    }

    /// <summary>Validates credentials and issues a new token, or returns null when they are wrong.</summary>
    public NightwatcherLoginResponse? Login(string? username, string? password)
    {
        var user = MatchUser(username, password);
        if (user is null)
        {
            return null;
        }

        var now = _time.GetUtcNow();
        var expiresAt = now.Add(TokenLifetime);
        var token = CreateToken();

        RemoveExpired(now);
        _sessions[token] = new Session(user.Username, user.Role, expiresAt);

        return new NightwatcherLoginResponse(token, user.Username, user.Role, expiresAt.UtcDateTime);
    }

    /// <summary>Resolves a bearer token to its user, or returns null when unknown or expired.</summary>
    public NightwatcherUserInfo? Validate(string? token)
    {
        if (string.IsNullOrWhiteSpace(token) || !_sessions.TryGetValue(token, out var session))
        {
            return null;
        }

        if (session.ExpiresAt <= _time.GetUtcNow())
        {
            _sessions.TryRemove(token, out _);
            return null;
        }

        return new NightwatcherUserInfo(session.Username, session.Role, session.ExpiresAt.UtcDateTime);
    }

    private static FixedUser? MatchUser(string? username, string? password)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password))
        {
            return null;
        }

        var trimmed = username.Trim();
        foreach (var user in Users)
        {
            if (string.Equals(user.Username, trimmed, StringComparison.Ordinal) &&
                string.Equals(user.Password, password, StringComparison.Ordinal))
            {
                return user;
            }
        }

        return null;
    }

    private static string CreateToken()
    {
        return Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
    }

    private void RemoveExpired(DateTimeOffset now)
    {
        foreach (var pair in _sessions)
        {
            if (pair.Value.ExpiresAt <= now)
            {
                _sessions.TryRemove(pair.Key, out _);
            }
        }
    }

    private sealed record FixedUser(string Username, string Password, string Role);

    private sealed record Session(string Username, string Role, DateTimeOffset ExpiresAt);
}
