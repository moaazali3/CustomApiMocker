using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MochApi.Tests;

/// <summary>
/// Wire-contract tests for the hidden Gateman mock endpoints consumed by Nightwatcher.
/// </summary>
public class NightwatcherContractTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;

    public NightwatcherContractTests(WebApplicationFactory<Program> factory)
    {
        _client = factory.CreateClient();
    }

    private static readonly string[] ExpectedApplianceIds = { "appliance-a", "appliance-b", "appliance-c" };

    // ---------------------------------------------------------------- 1. 200 + array + category

    [Theory]
    [InlineData("critical")]
    [InlineData("medium")]
    [InlineData("normal")]
    public async Task Endpoint_returns_200_json_array_with_correct_category_in_every_envelope(string category)
    {
        using var response = await _client.GetAsync($"/api/mock/nightwatcher/{category}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        var root = await TestJson.GetJsonAsync(_client, $"/api/mock/nightwatcher/{category}");
        Assert.Equal(JsonValueKind.Array, root.ValueKind);

        var envelopes = root.EnumerateArray().ToList();
        Assert.Equal(3, envelopes.Count);
        Assert.Equal(ExpectedApplianceIds.OrderBy(x => x), envelopes.Select(e => e.GetProperty("applianceId").GetString()!).OrderBy(x => x));

        foreach (var envelope in envelopes)
        {
            Assert.Equal(category, envelope.GetProperty("category").GetString());
        }
    }

    // ---------------------------------------------------------------- 2. shapes

    [Fact]
    public async Task Critical_response_matches_documented_shape()
    {
        var root = await TestJson.GetJsonAsync(_client, "/api/mock/nightwatcher/critical");

        foreach (var envelope in root.EnumerateArray())
        {
            TestJson.AssertExactProperties(envelope, "category", "applianceId", "timestamp", "data");
            var applianceId = envelope.GetProperty("applianceId").GetString();
            Assert.False(string.IsNullOrWhiteSpace(applianceId));
            TestJson.AssertUtcIso8601(envelope.GetProperty("timestamp"));

            var data = envelope.GetProperty("data");
            TestJson.AssertExactProperties(data, "appliance", "resources", "services");

            var appliance = data.GetProperty("appliance");
            TestJson.AssertExactProperties(
                appliance,
                "applianceId", "name", "model", "serialNumber", "firmwareVersion",
                "location", "status", "lastSeenAt");
            Assert.Equal(applianceId, appliance.GetProperty("applianceId").GetString());
            foreach (var textField in new[] { "name", "model", "serialNumber", "firmwareVersion", "location" })
            {
                Assert.False(string.IsNullOrWhiteSpace(appliance.GetProperty(textField).GetString()), textField);
            }
            Assert.Contains(appliance.GetProperty("status").GetString(), new[] { "online", "offline" });
            TestJson.AssertUtcIso8601(appliance.GetProperty("lastSeenAt"));

            var resources = data.GetProperty("resources");
            TestJson.AssertExactProperties(
                resources,
                "cpuPercent", "memoryPercent", "diskPercent", "temperatureCelsius", "uptimeSeconds");
            Assert.Equal(JsonValueKind.Number, resources.GetProperty("cpuPercent").ValueKind);
            Assert.Equal(JsonValueKind.Number, resources.GetProperty("memoryPercent").ValueKind);
            Assert.Equal(JsonValueKind.Number, resources.GetProperty("diskPercent").ValueKind);
            Assert.Equal(JsonValueKind.Number, resources.GetProperty("temperatureCelsius").ValueKind);
            Assert.True(resources.GetProperty("uptimeSeconds").TryGetInt64(out var uptime) && uptime > 0);

            var services = data.GetProperty("services");
            Assert.Equal(JsonValueKind.Array, services.ValueKind);
            var serviceList = services.EnumerateArray().ToList();
            Assert.NotEmpty(serviceList);
            foreach (var service in serviceList)
            {
                TestJson.AssertExactProperties(service, "name", "status", "version", "lastRestartAt");
                Assert.False(string.IsNullOrWhiteSpace(service.GetProperty("name").GetString()));
                Assert.Contains(service.GetProperty("status").GetString(), new[] { "running", "degraded", "down" });
                Assert.False(string.IsNullOrWhiteSpace(service.GetProperty("version").GetString()));
                TestJson.AssertUtcIso8601(service.GetProperty("lastRestartAt"));
            }
        }
    }

    [Fact]
    public async Task Medium_response_matches_documented_shape()
    {
        JsonElement root = default;
        var sawAtLeastOneSecurityEvent = false;

        // Security events are randomized per appliance, so poll a few times to observe event items.
        for (var attempt = 0; attempt < 15 && !sawAtLeastOneSecurityEvent; attempt++)
        {
            root = await TestJson.GetJsonAsync(_client, "/api/mock/nightwatcher/medium");
            sawAtLeastOneSecurityEvent = root.EnumerateArray()
                .Any(e => e.GetProperty("data").GetProperty("securityEvents").GetArrayLength() > 0);
        }

        Assert.True(sawAtLeastOneSecurityEvent, "Expected at least one security event across 15 polls.");

        foreach (var envelope in root.EnumerateArray())
        {
            TestJson.AssertExactProperties(envelope, "category", "applianceId", "timestamp", "data");
            TestJson.AssertUtcIso8601(envelope.GetProperty("timestamp"));

            var data = envelope.GetProperty("data");
            TestJson.AssertExactProperties(data, "securityEvents", "decisionStats", "networkStats");

            var events = data.GetProperty("securityEvents");
            Assert.Equal(JsonValueKind.Array, events.ValueKind);
            foreach (var evt in events.EnumerateArray())
            {
                TestJson.AssertExactProperties(evt, "eventId", "type", "severity", "message", "sourceIp", "occurredAt");
                Assert.False(string.IsNullOrWhiteSpace(evt.GetProperty("eventId").GetString()));
                Assert.False(string.IsNullOrWhiteSpace(evt.GetProperty("type").GetString()));
                Assert.Contains(evt.GetProperty("severity").GetString(), new[] { "low", "medium", "high" });
                Assert.False(string.IsNullOrWhiteSpace(evt.GetProperty("message").GetString()));
                Assert.Matches(@"^\d{1,3}(\.\d{1,3}){3}$", evt.GetProperty("sourceIp").GetString());
                TestJson.AssertUtcIso8601(evt.GetProperty("occurredAt"));
            }

            var decisionStats = data.GetProperty("decisionStats");
            TestJson.AssertExactProperties(decisionStats, "allowedCount", "blockedCount", "flaggedCount", "periodStart", "periodEnd");
            foreach (var counter in new[] { "allowedCount", "blockedCount", "flaggedCount" })
            {
                Assert.True(decisionStats.GetProperty(counter).TryGetInt64(out var value) && value >= 0);
            }
            var periodStart = TestJson.AssertUtcIso8601(decisionStats.GetProperty("periodStart"));
            var periodEnd = TestJson.AssertUtcIso8601(decisionStats.GetProperty("periodEnd"));
            Assert.True(periodStart <= periodEnd);
            Assert.Equal(TimeSpan.Zero, periodStart.TimeOfDay);

            var networkStats = data.GetProperty("networkStats");
            TestJson.AssertExactProperties(networkStats, "bytesIn", "bytesOut", "packetsIn", "packetsOut", "activeConnections");
            foreach (var counter in new[] { "bytesIn", "bytesOut", "packetsIn", "packetsOut" })
            {
                Assert.True(networkStats.GetProperty(counter).TryGetInt64(out var value) && value >= 0);
            }
            Assert.True(networkStats.GetProperty("activeConnections").TryGetInt32(out var connections) && connections >= 0);
        }
    }

    [Fact]
    public async Task Normal_response_matches_documented_shape()
    {
        var root = await TestJson.GetJsonAsync(_client, "/api/mock/nightwatcher/normal");

        foreach (var envelope in root.EnumerateArray())
        {
            TestJson.AssertExactProperties(envelope, "category", "applianceId", "timestamp", "data");
            TestJson.AssertUtcIso8601(envelope.GetProperty("timestamp"));

            var data = envelope.GetProperty("data");
            TestJson.AssertExactProperties(data, "sessionStats");

            var sessionStats = data.GetProperty("sessionStats");
            TestJson.AssertExactProperties(
                sessionStats,
                "activeSessions", "totalSessionsToday", "averageSessionDurationSeconds", "failedLoginAttempts");
            Assert.True(sessionStats.GetProperty("activeSessions").TryGetInt32(out var active) && active >= 0);
            Assert.True(sessionStats.GetProperty("totalSessionsToday").TryGetInt64(out var total) && total > 0);
            Assert.Equal(JsonValueKind.Number, sessionStats.GetProperty("averageSessionDurationSeconds").ValueKind);
            Assert.True(sessionStats.GetProperty("failedLoginAttempts").TryGetInt32(out var failed) && failed >= 0);
        }
    }

    // ---------------------------------------------------------------- 4. filtering

    [Theory]
    [InlineData("critical")]
    [InlineData("medium")]
    [InlineData("normal")]
    public async Task ApplianceId_filter_returns_single_element_array_for_that_appliance(string category)
    {
        var root = await TestJson.GetJsonAsync(_client, $"/api/mock/nightwatcher/{category}?applianceId=appliance-b");

        Assert.Equal(JsonValueKind.Array, root.ValueKind);
        Assert.Equal(1, root.GetArrayLength());
        var envelope = root[0];
        Assert.Equal("appliance-b", envelope.GetProperty("applianceId").GetString());
        Assert.Equal(category, envelope.GetProperty("category").GetString());
    }

    [Theory]
    [InlineData("critical")]
    [InlineData("medium")]
    [InlineData("normal")]
    public async Task Unknown_applianceId_returns_404(string category)
    {
        using var response = await _client.GetAsync($"/api/mock/nightwatcher/{category}?applianceId=appliance-zzz");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        Assert.False(string.IsNullOrWhiteSpace(doc.RootElement.GetProperty("error").GetString()));
    }

    // ---------------------------------------------------------------- 5. scenario=down

    [Fact]
    public async Task Scenario_down_makes_every_appliance_report_a_down_service()
    {
        var root = await TestJson.GetJsonAsync(_client, "/api/mock/nightwatcher/critical?scenario=down");

        var envelopes = root.EnumerateArray().ToList();
        Assert.Equal(3, envelopes.Count);

        foreach (var envelope in envelopes)
        {
            var appliance = envelope.GetProperty("data").GetProperty("appliance");
            Assert.Equal("offline", appliance.GetProperty("status").GetString());

            var services = envelope.GetProperty("data").GetProperty("services").EnumerateArray().ToList();
            Assert.NotEmpty(services);
            Assert.Contains(services, s => s.GetProperty("status").GetString() == "down");
            Assert.All(services, s => Assert.Equal("down", s.GetProperty("status").GetString()));
        }
    }

    [Fact]
    public async Task Scenario_healthy_makes_every_service_running()
    {
        var root = await TestJson.GetJsonAsync(_client, "/api/mock/nightwatcher/critical?scenario=healthy");

        foreach (var envelope in root.EnumerateArray())
        {
            var services = envelope.GetProperty("data").GetProperty("services").EnumerateArray().ToList();
            Assert.NotEmpty(services);
            Assert.All(services, s => Assert.Equal("running", s.GetProperty("status").GetString()));
        }
    }

    [Fact]
    public async Task Scenario_degraded_reports_exactly_one_degraded_service_per_appliance()
    {
        var root = await TestJson.GetJsonAsync(_client, "/api/mock/nightwatcher/critical?scenario=degraded");

        foreach (var envelope in root.EnumerateArray())
        {
            var statuses = envelope.GetProperty("data").GetProperty("services").EnumerateArray()
                .Select(s => s.GetProperty("status").GetString())
                .ToList();
            Assert.Equal(1, statuses.Count(s => s == "degraded"));
            Assert.DoesNotContain("down", statuses);
        }
    }

    [Fact]
    public async Task Unknown_scenario_returns_400()
    {
        using var response = await _client.GetAsync("/api/mock/nightwatcher/critical?scenario=melted");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // ---------------------------------------------------------------- 6. security events cap + ordering

    [Fact]
    public async Task Security_events_never_exceed_20_and_are_newest_first()
    {
        // Poll enough times that the rolling buffer is saturated for every appliance.
        for (var i = 0; i < 30; i++)
        {
            var root = await TestJson.GetJsonAsync(_client, "/api/mock/nightwatcher/medium");

            foreach (var envelope in root.EnumerateArray())
            {
                var events = envelope.GetProperty("data").GetProperty("securityEvents").EnumerateArray().ToList();
                Assert.True(events.Count <= 20, $"Expected <= 20 events, got {events.Count}.");

                var timestamps = events
                    .Select(e => DateTime.Parse(e.GetProperty("occurredAt").GetString()!, null, System.Globalization.DateTimeStyles.RoundtripKind))
                    .ToList();
                for (var j = 1; j < timestamps.Count; j++)
                {
                    Assert.True(timestamps[j - 1] >= timestamps[j], "securityEvents must be ordered newest first.");
                }

                var ids = events.Select(e => e.GetProperty("eventId").GetString()).ToList();
                Assert.Equal(ids.Count, ids.Distinct().Count());
            }
        }
    }

    // ---------------------------------------------------------------- CORS

    [Fact]
    public async Task New_endpoints_send_cors_headers_for_cross_origin_requests()
    {
        using var request = new HttpRequestMessage(HttpMethod.Options, "/api/mock/nightwatcher/critical");
        request.Headers.Add("Origin", "https://nightwatcher.example");
        request.Headers.Add("Access-Control-Request-Method", "GET");

        using var response = await _client.SendAsync(request);

        Assert.True(response.IsSuccessStatusCode, $"Preflight failed with {(int)response.StatusCode}.");
        Assert.True(response.Headers.TryGetValues("Access-Control-Allow-Origin", out var origins));
        Assert.Contains("*", origins);

        using var get = new HttpRequestMessage(HttpMethod.Get, "/api/mock/nightwatcher/normal");
        get.Headers.Add("Origin", "https://nightwatcher.example");
        using var getResponse = await _client.SendAsync(get);
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        Assert.True(getResponse.Headers.TryGetValues("Access-Control-Allow-Origin", out var getOrigins));
        Assert.Contains("*", getOrigins);
    }
}
