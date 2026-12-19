using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MochApi.Tests;

/// <summary>
/// Regression tests for the original mocker endpoints: create, retrieve, status/delay simulation.
/// </summary>
public class ExistingMockerTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;

    public ExistingMockerTests(WebApplicationFactory<Program> factory)
    {
        _client = factory.CreateClient();
    }

    private async Task<(string MockId, string Url)> CreateMockAsync()
    {
        var payload = new
        {
            message = "hello from the mocker",
            items = new[] { 1, 2, 3 },
            nested = new { ok = true },
        };

        using var response = await _client.PutAsJsonAsync("/api/mock", payload);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var mockId = body.GetProperty("mockId").GetString();
        var url = body.GetProperty("url").GetString();

        Assert.False(string.IsNullOrWhiteSpace(mockId));
        Assert.Equal(8, mockId!.Length);
        Assert.EndsWith($"/api/mock/{mockId}", url);
        Assert.Equal("24 Hours", body.GetProperty("expires_in").GetString());

        return (mockId, url!);
    }

    [Fact]
    public async Task Put_creates_a_mock_and_get_returns_the_same_payload()
    {
        var (_, url) = await CreateMockAsync();

        using var response = await _client.GetAsync(new Uri(url).PathAndQuery);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("hello from the mocker", body.GetProperty("message").GetString());
        Assert.Equal(new[] { 1, 2, 3 }, body.GetProperty("items").EnumerateArray().Select(x => x.GetInt32()).ToArray());
        Assert.True(body.GetProperty("nested").GetProperty("ok").GetBoolean());
    }

    [Fact]
    public async Task Get_with_status_query_returns_that_status_code_with_the_payload()
    {
        var (mockId, _) = await CreateMockAsync();

        using var response = await _client.GetAsync($"/api/mock/{mockId}?status=418");

        Assert.Equal((HttpStatusCode)418, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("hello from the mocker", body.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Get_with_delay_query_waits_before_responding()
    {
        var (mockId, _) = await CreateMockAsync();

        var stopwatch = Stopwatch.StartNew();
        using var response = await _client.GetAsync($"/api/mock/{mockId}?delay=300");
        stopwatch.Stop();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(stopwatch.ElapsedMilliseconds >= 250, $"Expected a delay of at least ~300 ms, elapsed was {stopwatch.ElapsedMilliseconds} ms.");
    }

    [Fact]
    public async Task Unknown_mock_id_returns_404()
    {
        using var response = await _client.GetAsync("/api/mock/doesnotexist");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Static_ui_is_still_served()
    {
        using var response = await _client.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Custom API Mocker", html, StringComparison.OrdinalIgnoreCase);
    }
}
