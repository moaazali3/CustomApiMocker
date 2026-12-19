using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MochApi.Tests;

/// <summary>
/// Tests for the hidden mock auth endpoints used by the Nightwatcher frontend:
/// login for both fixed test users, credential rejection, bearer-token /me and token expiry.
/// </summary>
public class NightwatcherAuthTests : IClassFixture<WebApplicationFactory<Program>>
{
    private const string LoginUrl = "/api/mock/nightwatcher/auth/login";
    private const string MeUrl = "/api/mock/nightwatcher/auth/me";
    private readonly HttpClient _client;

    public NightwatcherAuthTests(WebApplicationFactory<Program> factory)
    {
        _client = factory.CreateClient();
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> LoginAsync(HttpClient client, object body)
    {
        using var response = await client.PostAsJsonAsync(LoginUrl, body);
        var text = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(text);
        return (response.StatusCode, doc.RootElement.Clone());
    }

    private static async Task<JsonElement> LoginSuccessAsync(HttpClient client, string username, string password)
    {
        var (status, body) = await LoginAsync(client, new { username, password });
        Assert.True(status == HttpStatusCode.OK, $"Login for '{username}' returned {(int)status}: {body}");
        return body;
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> GetMeAsync(HttpClient client, string? authorization)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, MeUrl);
        if (authorization is not null)
        {
            request.Headers.TryAddWithoutValidation("Authorization", authorization);
        }

        using var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(text);
        return (response.StatusCode, doc.RootElement.Clone());
    }

    private static string ErrorOf(JsonElement body)
    {
        Assert.Equal(JsonValueKind.Object, body.ValueKind);
        var error = body.GetProperty("error").GetString();
        Assert.False(string.IsNullOrWhiteSpace(error));
        return error!;
    }

    // ---------------------------------------------------------------- login

    [Theory]
    [InlineData("admin", "admin123", "admin")]
    [InlineData("viewer", "viewer123", "viewer")]
    public async Task Login_with_valid_credentials_returns_token_and_profile(
        string username, string password, string expectedRole)
    {
        var before = DateTime.UtcNow;
        var body = await LoginSuccessAsync(_client, username, password);

        TestJson.AssertExactProperties(body, "token", "username", "role", "expiresAt");
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("token").GetString()));
        Assert.Equal(username, body.GetProperty("username").GetString());
        Assert.Equal(expectedRole, body.GetProperty("role").GetString());

        var expiresAt = TestJson.AssertUtcIso8601(body.GetProperty("expiresAt"));
        Assert.InRange(
            expiresAt,
            before.AddHours(8).AddSeconds(-5),
            DateTime.UtcNow.AddHours(8).AddSeconds(5));
    }

    [Fact]
    public async Task Login_for_two_users_issues_distinct_tokens()
    {
        var admin = await LoginSuccessAsync(_client, "admin", "admin123");
        var viewer = await LoginSuccessAsync(_client, "viewer", "viewer123");

        Assert.NotEqual(
            admin.GetProperty("token").GetString(),
            viewer.GetProperty("token").GetString());
    }

    [Theory]
    [InlineData("admin", "wrong-password")]
    [InlineData("admin", "admin1234")]
    [InlineData("Admin", "admin123")]
    [InlineData("viewer", "admin123")]
    [InlineData("viewer", "")]
    [InlineData("ghost", "admin123")]
    [InlineData("", "admin123")]
    public async Task Login_with_wrong_credentials_returns_401_with_error(string username, string password)
    {
        var (status, body) = await LoginAsync(_client, new { username, password });

        Assert.Equal(HttpStatusCode.Unauthorized, status);
        ErrorOf(body);
    }

    [Fact]
    public async Task Login_with_missing_password_field_returns_401_with_error()
    {
        var (status, body) = await LoginAsync(_client, new { username = "admin" });

        Assert.Equal(HttpStatusCode.Unauthorized, status);
        Assert.Equal("Invalid username or password.", ErrorOf(body));
    }

    // ---------------------------------------------------------------- /me

    [Theory]
    [InlineData("admin", "admin123", "admin")]
    [InlineData("viewer", "viewer123", "viewer")]
    public async Task Me_with_valid_token_returns_current_user(
        string username, string password, string expectedRole)
    {
        var login = await LoginSuccessAsync(_client, username, password);
        var token = login.GetProperty("token").GetString()!;

        using var request = new HttpRequestMessage(HttpMethod.Get, MeUrl);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var body = doc.RootElement;

        TestJson.AssertExactProperties(body, "username", "role", "expiresAt");
        Assert.Equal(username, body.GetProperty("username").GetString());
        Assert.Equal(expectedRole, body.GetProperty("role").GetString());
        Assert.Equal(
            login.GetProperty("expiresAt").GetString(),
            body.GetProperty("expiresAt").GetString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Bearer ")]
    [InlineData("Bearer not-a-real-token")]
    [InlineData("just-a-token")]
    [InlineData("Basic YWRtaW46YWRtaW4xMjM=")]
    public async Task Me_with_missing_or_invalid_token_returns_401_with_error(string? authorization)
    {
        var (status, body) = await GetMeAsync(_client, authorization);

        Assert.Equal(HttpStatusCode.Unauthorized, status);
        ErrorOf(body);
    }

    [Fact]
    public async Task Token_is_valid_for_8_hours_and_is_rejected_after_expiry()
    {
        var start = new DateTimeOffset(2026, 1, 10, 8, 0, 0, TimeSpan.Zero);
        var clock = new FakeTimeProvider(start);

        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(clock);
            }));
        using var client = factory.CreateClient();

        var login = await LoginSuccessAsync(client, "admin", "admin123");
        var token = login.GetProperty("token").GetString()!;
        var expiresAt = TestJson.AssertUtcIso8601(login.GetProperty("expiresAt"));
        Assert.Equal(start.AddHours(8).UtcDateTime, expiresAt);

        var valid = await GetMeAsync(client, "Bearer " + token);
        Assert.Equal(HttpStatusCode.OK, valid.Status);
        Assert.Equal("admin", valid.Body.GetProperty("username").GetString());

        // 7h59m after login the token still works.
        clock.Advance(TimeSpan.FromHours(8) - TimeSpan.FromMinutes(1));
        var stillValid = await GetMeAsync(client, "Bearer " + token);
        Assert.Equal(HttpStatusCode.OK, stillValid.Status);

        // Exactly 8h after login the token is expired.
        clock.Advance(TimeSpan.FromMinutes(1));
        var expired = await GetMeAsync(client, "Bearer " + token);
        Assert.Equal(HttpStatusCode.Unauthorized, expired.Status);
        ErrorOf(expired.Body);

        // It stays rejected on subsequent calls.
        var again = await GetMeAsync(client, "Bearer " + token);
        Assert.Equal(HttpStatusCode.Unauthorized, again.Status);
    }

    // ---------------------------------------------------------------- CORS + secrecy

    [Fact]
    public async Task Auth_endpoints_send_cors_headers_for_cross_origin_requests()
    {
        using var preflight = new HttpRequestMessage(HttpMethod.Options, LoginUrl);
        preflight.Headers.Add("Origin", "https://nightwatcher.example");
        preflight.Headers.Add("Access-Control-Request-Method", "POST");
        preflight.Headers.Add("Access-Control-Request-Headers", "content-type, authorization");

        using var preflightResponse = await _client.SendAsync(preflight);
        Assert.True(preflightResponse.IsSuccessStatusCode, $"Preflight returned {(int)preflightResponse.StatusCode}.");
        Assert.True(preflightResponse.Headers.TryGetValues("Access-Control-Allow-Origin", out var origins));
        Assert.Contains("*", origins);

        using var login = new HttpRequestMessage(HttpMethod.Post, LoginUrl)
        {
            Content = JsonContent.Create(new { username = "admin", password = "admin123" }),
        };
        login.Headers.Add("Origin", "https://nightwatcher.example");
        using var loginResponse = await _client.SendAsync(login);
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);
        Assert.True(loginResponse.Headers.TryGetValues("Access-Control-Allow-Origin", out var loginOrigins));
        Assert.Contains("*", loginOrigins);

        using var me = new HttpRequestMessage(HttpMethod.Get, MeUrl);
        me.Headers.Add("Origin", "https://nightwatcher.example");
        me.Headers.Add("Authorization", "Bearer invalid-token");
        using var meResponse = await _client.SendAsync(me);
        Assert.Equal(HttpStatusCode.Unauthorized, meResponse.StatusCode);
        Assert.True(meResponse.Headers.TryGetValues("Access-Control-Allow-Origin", out var meOrigins));
        Assert.Contains("*", meOrigins);
    }

    [Fact]
    public async Task Auth_endpoints_are_hidden_from_swagger_and_the_mocker_ui()
    {
        using var swagger = await _client.GetAsync("/swagger/v1/swagger.json");
        if (swagger.IsSuccessStatusCode)
        {
            var schema = await swagger.Content.ReadAsStringAsync();
            Assert.DoesNotContain("nightwatcher", schema, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("auth/login", schema, StringComparison.OrdinalIgnoreCase);
        }

        foreach (var asset in new[] { "/", "/index.html", "/app.js", "/style.css" })
        {
            using var response = await _client.GetAsync(asset);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var body = await response.Content.ReadAsStringAsync();
            Assert.DoesNotContain("nightwatcher", body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("auth/login", body, StringComparison.OrdinalIgnoreCase);
        }
    }

    private sealed class FakeTimeProvider : TimeProvider
    {
        private DateTimeOffset _utcNow;

        public FakeTimeProvider(DateTimeOffset start)
        {
            _utcNow = start;
        }

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
    }
}
