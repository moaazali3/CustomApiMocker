using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MochApi.Tests;

/// <summary>
/// Behavior tests: liveness of generated values, personality ranges, monotonic counters,
/// and scenario isolation (a scenario override must not leak into later requests).
/// </summary>
public class NightwatcherBehaviorTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;

    public NightwatcherBehaviorTests(WebApplicationFactory<Program> factory)
    {
        _client = factory.CreateClient();
    }

    private sealed record Range(double Min, double Max)
    {
        public void AssertContains(double value, string label)
        {
            Assert.True(value >= Min && value <= Max, $"{label}={value} is outside [{Min}, {Max}].");
        }
    }

    private sealed record Personality(
        string Id,
        Range Cpu,
        Range Memory,
        Range Disk,
        Range Temperature,
        Range ActiveSessions,
        Range FailedLogins);

    // Ranges mirror the personalities documented in README.md.
    private static readonly Personality ApplianceA = new(
        "appliance-a",
        new Range(20, 55), new Range(38, 62), new Range(40, 55), new Range(38, 52),
        new Range(2, 8), new Range(0, 2));

    private static readonly Personality ApplianceB = new(
        "appliance-b",
        new Range(60, 98.5), new Range(66, 84), new Range(62, 74), new Range(55, 68),
        new Range(6, 20), new Range(0, 6));

    private static readonly Personality ApplianceC = new(
        "appliance-c",
        new Range(74, 92), new Range(86, 97), new Range(88, 95), new Range(66, 80),
        new Range(10, 35), new Range(3, 15));

    private static readonly Personality[] Personalities = { ApplianceA, ApplianceB, ApplianceC };

    // ---------------------------------------------------------------- 3. values change + ranges

    [Fact]
    public async Task Critical_values_change_between_consecutive_calls_within_personality_ranges()
    {
        var previous = new Dictionary<string, (double Cpu, double Memory, double Disk, double Temperature)>();

        for (var poll = 0; poll < 15; poll++)
        {
            var root = await TestJson.GetJsonAsync(_client, "/api/mock/nightwatcher/critical");

            foreach (var personality in Personalities)
            {
                var envelope = TestJson.EnvelopeFor(root, personality.Id);
                var resources = envelope.GetProperty("data").GetProperty("resources");

                var cpu = TestJson.Number(resources, "cpuPercent");
                var memory = TestJson.Number(resources, "memoryPercent");
                var disk = TestJson.Number(resources, "diskPercent");
                var temperature = TestJson.Number(resources, "temperatureCelsius");

                personality.Cpu.AssertContains(cpu, $"{personality.Id}.cpu");
                personality.Memory.AssertContains(memory, $"{personality.Id}.memory");
                personality.Disk.AssertContains(disk, $"{personality.Id}.disk");
                personality.Temperature.AssertContains(temperature, $"{personality.Id}.temperature");

                // Appliance B only leaves its 60-85 band for documented spikes above 90.
                if (personality.Id == ApplianceB.Id && cpu > 85)
                {
                    Assert.True(cpu >= 90, $"appliance-b cpu={cpu} falls into the undocumented 85-90 gap.");
                }

                if (previous.TryGetValue(personality.Id, out var last))
                {
                    var changed = cpu != last.Cpu || memory != last.Memory || disk != last.Disk || temperature != last.Temperature;
                    Assert.True(changed, $"{personality.Id} resources did not change between consecutive calls.");
                }

                previous[personality.Id] = (cpu, memory, disk, temperature);
            }
        }
    }

    [Fact]
    public async Task Medium_counters_increase_monotonically_between_calls()
    {
        var previous = new Dictionary<string, (long Allowed, long Blocked, long Flagged, long BytesIn, long BytesOut, long PacketsIn, long PacketsOut)>();

        for (var poll = 0; poll < 5; poll++)
        {
            var root = await TestJson.GetJsonAsync(_client, "/api/mock/nightwatcher/medium");

            foreach (var personality in Personalities)
            {
                var data = TestJson.EnvelopeFor(root, personality.Id).GetProperty("data");
                var decision = data.GetProperty("decisionStats");
                var network = data.GetProperty("networkStats");

                var current = (
                    Allowed: decision.GetProperty("allowedCount").GetInt64(),
                    Blocked: decision.GetProperty("blockedCount").GetInt64(),
                    Flagged: decision.GetProperty("flaggedCount").GetInt64(),
                    BytesIn: network.GetProperty("bytesIn").GetInt64(),
                    BytesOut: network.GetProperty("bytesOut").GetInt64(),
                    PacketsIn: network.GetProperty("packetsIn").GetInt64(),
                    PacketsOut: network.GetProperty("packetsOut").GetInt64());

                if (previous.TryGetValue(personality.Id, out var last))
                {
                    Assert.True(current.Allowed > last.Allowed, "allowedCount must increase.");
                    Assert.True(current.Blocked >= last.Blocked, "blockedCount must not decrease.");
                    Assert.True(current.Flagged >= last.Flagged, "flaggedCount must not decrease.");
                    Assert.True(current.BytesIn > last.BytesIn, "bytesIn must increase.");
                    Assert.True(current.BytesOut > last.BytesOut, "bytesOut must increase.");
                    Assert.True(current.PacketsIn > last.PacketsIn, "packetsIn must increase.");
                    Assert.True(current.PacketsOut > last.PacketsOut, "packetsOut must increase.");
                }

                previous[personality.Id] = current;
            }
        }
    }

    [Fact]
    public async Task Normal_values_change_between_consecutive_calls_within_personality_ranges()
    {
        var previousTotal = new Dictionary<string, long>();

        for (var poll = 0; poll < 8; poll++)
        {
            var root = await TestJson.GetJsonAsync(_client, "/api/mock/nightwatcher/normal");

            foreach (var personality in Personalities)
            {
                var stats = TestJson.EnvelopeFor(root, personality.Id).GetProperty("data").GetProperty("sessionStats");
                var active = stats.GetProperty("activeSessions").GetInt32();
                var total = stats.GetProperty("totalSessionsToday").GetInt64();
                var avgDuration = stats.GetProperty("averageSessionDurationSeconds").GetDouble();
                var failed = stats.GetProperty("failedLoginAttempts").GetInt32();

                personality.ActiveSessions.AssertContains(active, $"{personality.Id}.activeSessions");
                personality.FailedLogins.AssertContains(failed, $"{personality.Id}.failedLoginAttempts");
                Assert.InRange(avgDuration, 120, 900);

                if (previousTotal.TryGetValue(personality.Id, out var lastTotal))
                {
                    Assert.True(total > lastTotal, "totalSessionsToday must increase between calls.");
                }

                previousTotal[personality.Id] = total;
            }
        }
    }

    // ---------------------------------------------------------------- fixed personalities

    [Fact]
    public async Task Service_state_personalities_never_change_between_requests()
    {
        for (var poll = 0; poll < 10; poll++)
        {
            var root = await TestJson.GetJsonAsync(_client, "/api/mock/nightwatcher/critical");

            var a = ServicesOf(TestJson.EnvelopeFor(root, "appliance-a"));
            Assert.All(a.Values, status => Assert.Equal("running", status));

            var b = ServicesOf(TestJson.EnvelopeFor(root, "appliance-b"));
            Assert.Equal("running", b["gateway-agent"]);
            Assert.Equal("degraded", b["telemetry-relay"]);
            Assert.Equal("running", b["policy-engine"]);

            var c = ServicesOf(TestJson.EnvelopeFor(root, "appliance-c"));
            Assert.Equal("running", c["gateway-agent"]);
            Assert.Equal("running", c["telemetry-relay"]);
            Assert.Equal("down", c["policy-engine"]);

            foreach (var id in new[] { "appliance-a", "appliance-b", "appliance-c" })
            {
                var appliance = TestJson.EnvelopeFor(root, id).GetProperty("data").GetProperty("appliance");
                Assert.Equal("online", appliance.GetProperty("status").GetString());
                Assert.Equal(id, appliance.GetProperty("applianceId").GetString());
            }
        }
    }

    [Fact]
    public async Task Scenario_override_does_not_leak_into_the_next_request()
    {
        var down = await TestJson.GetJsonAsync(_client, "/api/mock/nightwatcher/critical?scenario=down");
        Assert.All(down.EnumerateArray(), e =>
        {
            var resources = e.GetProperty("data").GetProperty("resources");
            new Range(85, 98).AssertContains(TestJson.Number(resources, "cpuPercent"), "down.cpu");
            new Range(88, 97).AssertContains(TestJson.Number(resources, "memoryPercent"), "down.memory");
        });

        var after = await TestJson.GetJsonAsync(_client, "/api/mock/nightwatcher/critical");

        Assert.All(ServicesOf(TestJson.EnvelopeFor(after, "appliance-a")).Values, s => Assert.Equal("running", s));
        Assert.Equal("degraded", ServicesOf(TestJson.EnvelopeFor(after, "appliance-b"))["telemetry-relay"]);
        Assert.Equal("down", ServicesOf(TestJson.EnvelopeFor(after, "appliance-c"))["policy-engine"]);
        Assert.Equal("online", TestJson.EnvelopeFor(after, "appliance-c").GetProperty("data").GetProperty("appliance").GetProperty("status").GetString());
    }

    [Fact]
    public async Task Appliance_filter_with_scenario_returns_single_envelope_with_override()
    {
        var root = await TestJson.GetJsonAsync(_client, "/api/mock/nightwatcher/critical?applianceId=appliance-a&scenario=down");

        Assert.Equal(1, root.GetArrayLength());
        var envelope = root[0];
        Assert.Equal("appliance-a", envelope.GetProperty("applianceId").GetString());
        Assert.All(ServicesOf(envelope).Values, s => Assert.Equal("down", s));
    }

    private static Dictionary<string, string> ServicesOf(JsonElement envelope)
    {
        return envelope.GetProperty("data").GetProperty("services").EnumerateArray()
            .ToDictionary(
                s => s.GetProperty("name").GetString()!,
                s => s.GetProperty("status").GetString()!);
    }
}
