using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using MochApi.Nightwatcher;

namespace MochApi.Tests;

/// <summary>
/// Tests for the hidden tester control surface: control page, persistent overrides,
/// event injection, reset, and the live-preview wiring on the page.
/// </summary>
public class NightwatcherControlTests : IClassFixture<WebApplicationFactory<Program>>
{
    private const string ControlBase = "/nw-control-9f3a7c";
    private readonly HttpClient _client;

    public NightwatcherControlTests(WebApplicationFactory<Program> factory)
    {
        _client = factory.CreateClient();
    }

    private async Task<JsonElement> PostAsync(string path, object body, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var response = await _client.PostAsJsonAsync(ControlBase + path, body);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(expected == response.StatusCode, $"POST {path} returned {(int)response.StatusCode}: {text}");
        using var doc = JsonDocument.Parse(text);
        return doc.RootElement.Clone();
    }

    private async Task ResetAsync()
    {
        await PostAsync("/api/reset", new { });
    }

    private static JsonElement Envelope(JsonElement critical, string applianceId) => TestJson.EnvelopeFor(critical, applianceId);

    private static Dictionary<string, string> ServiceStatuses(JsonElement envelope)
    {
        return envelope.GetProperty("data").GetProperty("services").EnumerateArray()
            .ToDictionary(s => s.GetProperty("name").GetString()!, s => s.GetProperty("status").GetString()!);
    }

    // ---------------------------------------------------------------- page serving & secrecy

    [Fact]
    public async Task Control_page_is_served_at_the_hidden_path_as_a_self_contained_html_page()
    {
        using var response = await _client.GetAsync(ControlBase);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);

        var html = await response.Content.ReadAsStringAsync();

        // Interactive controls required on the page.
        foreach (var marker in new[]
                 {
                     "Nightwatcher Mock Control", "Reset all", "Force down", "Force up", "Inject event", "Set levels",
                     "Live JSON preview", "Auto-refresh every 3 s", "Refresh now", "Copy JSON", "Copy URL",
                 })
        {
            Assert.Contains(marker, html);
        }

        // Live preview wiring: endpoint + appliance selectors, full URL display and the real mock endpoints.
        foreach (var marker in new[]
                 {
                     "id=\"previewEndpoint\"", "id=\"previewAppliance\"", "id=\"previewUrl\"", "id=\"previewJson\"",
                     "id=\"copyJsonBtn\"", "id=\"copyUrlBtn\"", "id=\"refreshPreviewBtn\"", "id=\"autoRefresh\"",
                     "/api/mock/nightwatcher/", "location.origin", "JSON.stringify(JSON.parse(text), null, 2)",
                     "?applianceId=", "REFRESH_MS = 3000",
                 })
        {
            Assert.Contains(marker, html);
        }

        // Single static page: no external scripts / stylesheets.
        Assert.DoesNotContain("<script src", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<link rel=\"stylesheet\"", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Control_page_is_not_linked_from_the_main_ui_or_swagger()
    {
        foreach (var asset in new[] { "/", "/index.html", "/app.js", "/style.css" })
        {
            using var response = await _client.GetAsync(asset);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var body = await response.Content.ReadAsStringAsync();

            Assert.DoesNotContain("nw-control", body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("nightwatcher", body, StringComparison.OrdinalIgnoreCase);
        }

        // The hidden mock and control routes must not leak into Swagger either.
        using var swagger = await _client.GetAsync("/swagger/v1/swagger.json");
        if (swagger.IsSuccessStatusCode)
        {
            var schema = await swagger.Content.ReadAsStringAsync();
            Assert.DoesNotContain("nightwatcher", schema, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("nw-control", schema, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Control_page_api_reference_lists_mock_auth_endpoints_test_users_and_try_it_controls()
    {
        using var response = await _client.GetAsync(ControlBase);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();

        foreach (var marker in new[]
                 {
                     "API reference",
                     "/api/mock/nightwatcher/auth/login",
                     "/api/mock/nightwatcher/auth/me",
                     "Authorization: Bearer",
                     "admin123", "viewer123",
                     "not real security", "8 hours",
                     "Test users",
                     "id=\"authUsername\"", "id=\"authPassword\"",
                     "id=\"useAdminBtn\"", "id=\"useViewerBtn\"",
                     "id=\"authLoginBtn\"", "id=\"authMeBtn\"", "id=\"authClearBtn\"",
                     "id=\"authTokenValue\"", "id=\"authLoginResult\"", "id=\"authMeResult\"",
                     "calls the real mock auth endpoints",
                 })
        {
            Assert.Contains(marker, html);
        }

        // The try-it controls must call the real hidden mock auth routes, not the control API.
        Assert.Contains("'/api/mock/nightwatcher/auth'", html);

        // The reference also keeps the existing data/control endpoints discoverable.
        foreach (var other in new[] { "/api/mock/nightwatcher/critical", "/nw-control-9f3a7c/api/state", "/nw-control-9f3a7c/api/reset" })
        {
            Assert.Contains(other, html);
        }
    }

    [Fact]
    public async Task Control_page_renders_the_API_reference_from_the_embedded_AGENTS_md_source()
    {
        using var response = await _client.GetAsync(ControlBase);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();

        var agentsPath = FindRepoFile("AGENTS.md");
        var onDisk = (await File.ReadAllTextAsync(agentsPath))
            .Replace("\r\n", "\n").Replace('\r', '\n').Trim() + "\n";

        // The embedded copy must be the repository AGENTS.md, and the served page must contain its rendering.
        Assert.Equal(onDisk, NightwatcherApiReference.Markdown);
        Assert.Contains(NightwatcherApiReference.RenderHtml(), html);
        Assert.DoesNotContain(NightwatcherApiReference.PageMarker, html);

        Assert.Contains("<h2 id=\"apiReferenceTitle\">API Reference</h2>", html);
        Assert.Contains("<div id=\"apiReferenceBody\" class=\"api-ref-body\">", html);
        foreach (var marker in new[]
                 {
                     "<pre><code", "<table class=\"ref-table\">", "<blockquote>", "<code>Authorization: Bearer",
                     "<h3>Backend-facing: Gateman data feed</h3>",
                     "<h3>Frontend-facing: mock auth</h3>",
                     "<h3>Hidden tester control page</h3>",
                     "<h3>Example responses</h3>",
                     "<h2>Rules for working in this repository</h2>",
                     "<h2>How to extend</h2>",
                     "<h2>Removing the Nightwatcher mock</h2>",
                 })
        {
            Assert.Contains(marker, html);
        }
    }

    [Fact]
    public void AGENTS_md_documents_every_wire_field_and_nightwatcher_route()
    {
        var agents = NightwatcherApiReference.Markdown;

        foreach (var field in new[]
                 {
                     "category", "applianceId", "timestamp", "data", "appliance", "resources", "services",
                     "name", "model", "serialNumber", "firmwareVersion", "location", "status", "lastSeenAt",
                     "cpuPercent", "memoryPercent", "diskPercent", "temperatureCelsius", "uptimeSeconds",
                     "version", "lastRestartAt", "securityEvents", "decisionStats", "networkStats",
                     "eventId", "type", "severity", "message", "sourceIp", "occurredAt",
                     "allowedCount", "blockedCount", "flaggedCount", "periodStart", "periodEnd",
                     "bytesIn", "bytesOut", "packetsIn", "packetsOut", "activeConnections",
                     "sessionStats", "activeSessions", "totalSessionsToday", "averageSessionDurationSeconds", "failedLoginAttempts",
                     "token", "username", "role", "expiresAt",
                     "defaultPersonality", "scenarioOverride", "effectiveState", "services", "defaultStatus",
                     "effectiveStatus", "overrideStatus", "cpuOverride", "memoryOverride", "currentCpu", "currentMemory",
                     "securityEventCount", "injectedEvent", "appliances", "generatedAt",
                 })
        {
            Assert.Contains(field, agents);
        }

        foreach (var route in new[]
                 {
                     "GET /api/mock/nightwatcher/critical", "GET /api/mock/nightwatcher/medium", "GET /api/mock/nightwatcher/normal",
                     "POST /api/mock/nightwatcher/auth/login", "GET /api/mock/nightwatcher/auth/me",
                     "GET /nw-control-9f3a7c", "GET /nw-control-9f3a7c/api/state",
                     "POST /nw-control-9f3a7c/api/appliances/{applianceId}/scenario",
                     "POST /nw-control-9f3a7c/api/appliances/{applianceId}/services/{serviceName}/override",
                     "POST /nw-control-9f3a7c/api/appliances/{applianceId}/resources",
                     "POST /nw-control-9f3a7c/api/appliances/{applianceId}/events",
                     "POST /nw-control-9f3a7c/api/reset",
                 })
        {
            Assert.Contains(route, agents);
        }

        foreach (var fact in new[]
                 {
                     "admin123", "viewer123", "8 hours", "not real security", "appliance-a", "appliance-b", "appliance-c",
                     "Unknown scenario", "Appliance '<id>' not found.", "Invalid username or password.",
                     "Authorization: Bearer", "feature/nightwatcher-mock", "main", "dotnet test MochApi.slnx",
                     "in-memory", "nightwatcher", "Removing the Nightwatcher mock",
                 })
        {
            Assert.Contains(fact, agents);
        }
    }

    private static string FindRepoFile(string fileName)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, fileName);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new FileNotFoundException($"{fileName} was not found above {AppContext.BaseDirectory}.");
    }

    [Fact]
    public async Task State_endpoint_lists_appliances_with_services_and_control_fields()
    {
        await ResetAsync();

        var state = await TestJson.GetJsonAsync(_client, ControlBase + "/api/state");
        var appliances = state.GetProperty("appliances").EnumerateArray().ToList();

        Assert.Equal(new[] { "appliance-a", "appliance-b", "appliance-c" }, appliances.Select(a => a.GetProperty("applianceId").GetString()));

        foreach (var appliance in appliances)
        {
            TestJson.AssertExactProperties(
                appliance,
                "applianceId", "name", "defaultPersonality", "scenarioOverride", "effectiveState", "services",
                "cpuOverride", "memoryOverride", "currentCpu", "currentMemory", "securityEventCount");
            Assert.Equal(JsonValueKind.Null, appliance.GetProperty("scenarioOverride").ValueKind);
            Assert.Equal(JsonValueKind.Null, appliance.GetProperty("cpuOverride").ValueKind);
            Assert.Equal(JsonValueKind.Null, appliance.GetProperty("memoryOverride").ValueKind);
            Assert.Equal(3, appliance.GetProperty("services").GetArrayLength());

            foreach (var service in appliance.GetProperty("services").EnumerateArray())
            {
                TestJson.AssertExactProperties(service, "name", "version", "defaultStatus", "effectiveStatus", "overrideStatus");
                Assert.Equal(JsonValueKind.Null, service.GetProperty("overrideStatus").ValueKind);
            }
        }

        Assert.Equal("healthy", appliances[0].GetProperty("defaultPersonality").GetString());
        Assert.Equal("degraded", appliances[1].GetProperty("defaultPersonality").GetString());
        Assert.Equal("critical", appliances[2].GetProperty("defaultPersonality").GetString());
    }

    // ---------------------------------------------------------------- persistent scenario overrides

    [Fact]
    public async Task Scenario_override_persists_and_is_reflected_in_the_next_critical_response()
    {
        await ResetAsync();

        await PostAsync("/api/appliances/appliance-a/scenario", new { scenario = "down" });

        // Two consecutive polls: the override must stick, and only appliance-a is affected.
        for (var poll = 0; poll < 2; poll++)
        {
            var critical = await TestJson.GetJsonAsync(_client, "/api/mock/nightwatcher/critical");
            var a = Envelope(critical, "appliance-a");

            Assert.Equal("offline", a.GetProperty("data").GetProperty("appliance").GetProperty("status").GetString());
            Assert.All(ServiceStatuses(a).Values, s => Assert.Equal("down", s));
            var resources = a.GetProperty("data").GetProperty("resources");
            Assert.InRange(TestJson.Number(resources, "cpuPercent"), 85, 98);
            Assert.InRange(TestJson.Number(resources, "memoryPercent"), 88, 97);

            // Others keep their built-in personalities.
            var b = Envelope(critical, "appliance-b");
            Assert.Equal("degraded", ServiceStatuses(b)["telemetry-relay"]);
            Assert.Equal("online", b.GetProperty("data").GetProperty("appliance").GetProperty("status").GetString());

            var c = Envelope(critical, "appliance-c");
            Assert.Equal("down", ServiceStatuses(c)["policy-engine"]);
            Assert.Equal("running", ServiceStatuses(c)["gateway-agent"]);
        }

        await PostAsync("/api/appliances/appliance-a/scenario", new { scenario = "healthy" });
        var healthy = Envelope(await TestJson.GetJsonAsync(_client, "/api/mock/nightwatcher/critical"), "appliance-a");
        Assert.All(ServiceStatuses(healthy).Values, s => Assert.Equal("running", s));
        Assert.InRange(TestJson.Number(healthy.GetProperty("data").GetProperty("resources"), "cpuPercent"), 20, 55);

        // Scenario "default" restores the appliance's own personality.
        await PostAsync("/api/appliances/appliance-b/scenario", new { scenario = "healthy" });
        var bHealthy = Envelope(await TestJson.GetJsonAsync(_client, "/api/mock/nightwatcher/critical"), "appliance-b");
        Assert.Equal("running", ServiceStatuses(bHealthy)["telemetry-relay"]);

        await PostAsync("/api/appliances/appliance-b/scenario", new { scenario = "default" });
        var bDefault = Envelope(await TestJson.GetJsonAsync(_client, "/api/mock/nightwatcher/critical"), "appliance-b");
        Assert.Equal("degraded", ServiceStatuses(bDefault)["telemetry-relay"]);
    }

    [Fact]
    public async Task Scenario_override_validation_errors()
    {
        await ResetAsync();

        await PostAsync("/api/appliances/appliance-a/scenario", new { scenario = "exploded" }, HttpStatusCode.BadRequest);
        await PostAsync("/api/appliances/appliance-zzz/scenario", new { scenario = "down" }, HttpStatusCode.NotFound);
    }

    // ---------------------------------------------------------------- service overrides

    [Fact]
    public async Task Forced_service_down_and_up_are_reflected_in_critical_until_cleared()
    {
        await ResetAsync();

        // Force a healthy appliance's service down.
        await PostAsync("/api/appliances/appliance-a/services/telemetry-relay/override", new { status = "down" });

        var critical = await TestJson.GetJsonAsync(_client, "/api/mock/nightwatcher/critical");
        var a = Envelope(critical, "appliance-a");
        Assert.Equal("down", ServiceStatuses(a)["telemetry-relay"]);
        Assert.Equal("running", ServiceStatuses(a)["gateway-agent"]);
        Assert.Equal("running", ServiceStatuses(a)["policy-engine"]);

        // Force it back up.
        await PostAsync("/api/appliances/appliance-a/services/telemetry-relay/override", new { status = "running" });
        a = Envelope(await TestJson.GetJsonAsync(_client, "/api/mock/nightwatcher/critical"), "appliance-a");
        Assert.Equal("running", ServiceStatuses(a)["telemetry-relay"]);

        // Force the critical appliance's down service back up.
        await PostAsync("/api/appliances/appliance-c/services/policy-engine/override", new { status = "running" });
        var c = Envelope(await TestJson.GetJsonAsync(_client, "/api/mock/nightwatcher/critical"), "appliance-c");
        Assert.Equal("running", ServiceStatuses(c)["policy-engine"]);

        // Clearing the override returns it to the personality default (down).
        await PostAsync("/api/appliances/appliance-c/services/policy-engine/override", new { status = "default" });
        c = Envelope(await TestJson.GetJsonAsync(_client, "/api/mock/nightwatcher/critical"), "appliance-c");
        Assert.Equal("down", ServiceStatuses(c)["policy-engine"]);

        await PostAsync("/api/appliances/appliance-a/services/nope/override", new { status = "down" }, HttpStatusCode.NotFound);
        await PostAsync("/api/appliances/appliance-a/services/telemetry-relay/override", new { status = "sideways" }, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Forced_service_override_wins_over_appliance_scenario()
    {
        await ResetAsync();

        await PostAsync("/api/appliances/appliance-b/scenario", new { scenario = "down" });
        await PostAsync("/api/appliances/appliance-b/services/gateway-agent/override", new { status = "running" });

        var b = Envelope(await TestJson.GetJsonAsync(_client, "/api/mock/nightwatcher/critical"), "appliance-b");
        var services = ServiceStatuses(b);

        Assert.Equal("running", services["gateway-agent"]);
        Assert.Equal("down", services["telemetry-relay"]);
        Assert.Equal("down", services["policy-engine"]);
    }

    // ---------------------------------------------------------------- CPU / memory pins

    [Fact]
    public async Task Resource_pins_are_reflected_exactly_in_critical_until_cleared()
    {
        await ResetAsync();

        await PostAsync("/api/appliances/appliance-a/resources", new { cpuPercent = 91.5, memoryPercent = 77.7 });

        for (var poll = 0; poll < 2; poll++)
        {
            var a = Envelope(await TestJson.GetJsonAsync(_client, "/api/mock/nightwatcher/critical"), "appliance-a");
            var resources = a.GetProperty("data").GetProperty("resources");

            Assert.Equal(91.5, TestJson.Number(resources, "cpuPercent"));
            Assert.Equal(77.7, TestJson.Number(resources, "memoryPercent"));

            // Non-pinned metrics keep their personality ranges.
            Assert.InRange(TestJson.Number(resources, "diskPercent"), 40, 55);
            Assert.InRange(TestJson.Number(resources, "temperatureCelsius"), 38, 52);
        }

        var state = await TestJson.GetJsonAsync(_client, ControlBase + "/api/state");
        var aState = state.GetProperty("appliances")[0];
        Assert.Equal(91.5, aState.GetProperty("cpuOverride").GetDouble());
        Assert.Equal(77.7, aState.GetProperty("memoryOverride").GetDouble());

        // Clear pins: automatic values resume inside the personality range.
        await PostAsync("/api/appliances/appliance-a/resources", new { cpuPercent = (double?)null, memoryPercent = (double?)null });
        var cleared = Envelope(await TestJson.GetJsonAsync(_client, "/api/mock/nightwatcher/critical"), "appliance-a");
        var clearedResources = cleared.GetProperty("data").GetProperty("resources");
        Assert.InRange(TestJson.Number(clearedResources, "cpuPercent"), 20, 55);
        Assert.InRange(TestJson.Number(clearedResources, "memoryPercent"), 38, 62);

        await PostAsync("/api/appliances/appliance-a/resources", new { cpuPercent = 101.0, memoryPercent = (double?)null }, HttpStatusCode.BadRequest);
        await PostAsync("/api/appliances/appliance-a/resources", new { cpuPercent = -1.0, memoryPercent = (double?)null }, HttpStatusCode.BadRequest);
    }

    // ---------------------------------------------------------------- injected security events

    [Fact]
    public async Task Injected_event_is_reflected_in_the_next_medium_response_newest_first()
    {
        await ResetAsync();

        var inject = await PostAsync("/api/appliances/appliance-a/events", new { severity = "high" });
        var injectedEvent = inject.GetProperty("injectedEvent");
        var eventId = injectedEvent.GetProperty("eventId").GetString();
        Assert.Equal("high", injectedEvent.GetProperty("severity").GetString());

        var medium = await TestJson.GetJsonAsync(_client, "/api/mock/nightwatcher/medium?applianceId=appliance-a");
        Assert.Equal(1, medium.GetArrayLength());

        var events = medium[0].GetProperty("data").GetProperty("securityEvents").EnumerateArray().ToList();
        Assert.NotEmpty(events);
        Assert.True(events.Count <= 20);

        var injected = events.Single(e => e.GetProperty("eventId").GetString() == eventId);
        Assert.Equal("high", injected.GetProperty("severity").GetString());
        Assert.False(string.IsNullOrWhiteSpace(injected.GetProperty("type").GetString()));

        // The response as a whole stays newest-first.
        var timestamps = events
            .Select(e => DateTime.Parse(e.GetProperty("occurredAt").GetString()!, null, System.Globalization.DateTimeStyles.RoundtripKind))
            .ToList();
        for (var j = 1; j < timestamps.Count; j++)
        {
            Assert.True(timestamps[j - 1] >= timestamps[j], "securityEvents must be ordered newest first.");
        }

        // It persists in the rolling buffer on later polls.
        var later = await TestJson.GetJsonAsync(_client, "/api/mock/nightwatcher/medium?applianceId=appliance-a");
        var laterIds = later[0].GetProperty("data").GetProperty("securityEvents").EnumerateArray()
            .Select(e => e.GetProperty("eventId").GetString())
            .ToList();
        Assert.Contains(eventId, laterIds);
        Assert.True(laterIds.Count <= 20);

        await PostAsync("/api/appliances/appliance-a/events", new { severity = "catastrophic" }, HttpStatusCode.BadRequest);
        await PostAsync("/api/appliances/appliance-zzz/events", new { severity = "low" }, HttpStatusCode.NotFound);
    }

    // ---------------------------------------------------------------- reset

    [Fact]
    public async Task Reset_restores_default_personalities_and_clears_all_injected_state()
    {
        await ResetAsync();

        // Dirty every kind of state.
        await PostAsync("/api/appliances/appliance-a/scenario", new { scenario = "down" });
        await PostAsync("/api/appliances/appliance-b/services/telemetry-relay/override", new { status = "running" });
        await PostAsync("/api/appliances/appliance-a/resources", new { cpuPercent = 99.0, memoryPercent = 95.0 });
        var inject = await PostAsync("/api/appliances/appliance-a/events", new { severity = "high" });
        var injectedId = inject.GetProperty("injectedEvent").GetProperty("eventId").GetString();

        // Poll the read endpoints to advance counters and fill buffers.
        for (var i = 0; i < 4; i++)
        {
            await _client.GetAsync("/api/mock/nightwatcher/medium");
            await _client.GetAsync("/api/mock/nightwatcher/normal");
        }

        using var resetResponse = await _client.PostAsJsonAsync(ControlBase + "/api/reset", new { });
        Assert.Equal(HttpStatusCode.OK, resetResponse.StatusCode);

        var snapshot = await resetResponse.Content.ReadFromJsonAsync<JsonElement>();
        foreach (var appliance in snapshot.GetProperty("appliances").EnumerateArray())
        {
            Assert.Equal(JsonValueKind.Null, appliance.GetProperty("scenarioOverride").ValueKind);
            Assert.Equal(JsonValueKind.Null, appliance.GetProperty("cpuOverride").ValueKind);
            Assert.Equal(JsonValueKind.Null, appliance.GetProperty("memoryOverride").ValueKind);
            Assert.Equal(0, appliance.GetProperty("securityEventCount").GetInt32());
            Assert.All(appliance.GetProperty("services").EnumerateArray(), s =>
                Assert.Equal(JsonValueKind.Null, s.GetProperty("overrideStatus").ValueKind));
        }

        // Next critical poll shows the built-in personalities again.
        var critical = await TestJson.GetJsonAsync(_client, "/api/mock/nightwatcher/critical");

        var a = Envelope(critical, "appliance-a");
        Assert.Equal("online", a.GetProperty("data").GetProperty("appliance").GetProperty("status").GetString());
        Assert.All(ServiceStatuses(a).Values, s => Assert.Equal("running", s));
        Assert.InRange(TestJson.Number(a.GetProperty("data").GetProperty("resources"), "cpuPercent"), 20, 55);

        var b = Envelope(critical, "appliance-b");
        Assert.Equal("degraded", ServiceStatuses(b)["telemetry-relay"]);
        Assert.Equal("running", ServiceStatuses(b)["gateway-agent"]);

        var c = Envelope(critical, "appliance-c");
        Assert.Equal("down", ServiceStatuses(c)["policy-engine"]);
        Assert.InRange(TestJson.Number(c.GetProperty("data").GetProperty("resources"), "memoryPercent"), 86, 97);

        // Day counters are back to their startup values: one normal poll only adds 1-6 sessions to 124.
        var normal = await TestJson.GetJsonAsync(_client, "/api/mock/nightwatcher/normal?applianceId=appliance-a");
        var totalSessions = normal[0].GetProperty("data").GetProperty("sessionStats").GetProperty("totalSessionsToday").GetInt64();
        Assert.InRange(totalSessions, 125, 130);

        // Medium counters restarted, and the injected event is gone.
        var medium = await TestJson.GetJsonAsync(_client, "/api/mock/nightwatcher/medium?applianceId=appliance-a");
        var allowed = medium[0].GetProperty("data").GetProperty("decisionStats").GetProperty("allowedCount").GetInt64();
        Assert.InRange(allowed, 5, 40);
        var ids = medium[0].GetProperty("data").GetProperty("securityEvents").EnumerateArray()
            .Select(e => e.GetProperty("eventId").GetString())
            .ToList();
        Assert.DoesNotContain(injectedId, ids);
    }
}
