namespace MochApi.Nightwatcher;

/// <summary>
/// In-memory generator that stands in for the real Gateman service until it exists.
/// Simulates three appliances with fixed personalities; values jitter on every request
/// while staying inside each appliance's personality ranges. Counters are monotonic
/// per appliance while the process runs (decision stats and today-session counters reset
/// at UTC midnight, everything resets on process restart). No persistence by design.
/// </summary>
public sealed class GatemanMockService
{
    private const int MaxSecurityEvents = 20;

    private static readonly Range AverageSessionDurationRange = new(120, 900);

    private readonly object _gate = new();
    private readonly Random _random = new();
    private readonly DateTime _startedAt = DateTime.UtcNow;
    private readonly List<ApplianceState> _appliances;

    public GatemanMockService()
    {
        var now = _startedAt;
        _appliances = new List<ApplianceState>
        {
            new(ApplianceA, now),
            new(ApplianceB, now),
            new(ApplianceC, now),
        };
    }

    // ------------------------------------------------------------------ critical

    public IReadOnlyList<Envelope<CriticalData>>? GetCritical(string? applianceId, MockScenario scenario)
    {
        lock (_gate)
        {
            var targets = ResolveTargets(applianceId);
            if (targets is null)
            {
                return null;
            }

            var now = DateTime.UtcNow;
            var envelopes = new List<Envelope<CriticalData>>(targets.Count);

            foreach (var state in targets)
            {
                var profile = state.Profile;

                // Per-request scenario wins for that request; otherwise the persisted control override
                // applies; otherwise the appliance keeps its built-in personality.
                var effectiveScenario = scenario != MockScenario.None
                    ? scenario
                    : state.ScenarioOverride ?? MockScenario.None;

                double cpu;
                double memory;
                double disk;
                double temperature;

                if (effectiveScenario == MockScenario.None)
                {
                    state.Cpu = NextCpu(state);
                    state.Memory = NextMetric(state.Memory, profile.Resources.Memory, profile.MemoryStep);
                    state.Disk = NextMetric(state.Disk, profile.Resources.Disk, profile.DiskStep);
                    state.Temperature = NextMetric(state.Temperature, profile.Resources.Temperature, profile.TemperatureStep);

                    cpu = state.Cpu;
                    memory = state.Memory;
                    disk = state.Disk;
                    temperature = state.Temperature;
                }
                else
                {
                    var ranges = ScenarioResources(effectiveScenario);
                    cpu = SampleRange(ranges.Cpu);
                    memory = SampleRange(ranges.Memory);
                    disk = SampleRange(ranges.Disk);
                    temperature = SampleRange(ranges.Temperature);
                }

                // Tester-pinned levels from the control page override generated CPU / memory.
                if (state.CpuOverride is { } forcedCpu)
                {
                    cpu = forcedCpu;
                }

                if (state.MemoryOverride is { } forcedMemory)
                {
                    memory = forcedMemory;
                }

                var resources = new ResourceSnapshot(cpu, memory, disk, temperature, UptimeSeconds(state, now));

                var applianceStatus = effectiveScenario == MockScenario.Down
                    ? ApplianceStatuses.Offline
                    : ApplianceStatuses.Online;

                var lastSeenAt = effectiveScenario == MockScenario.Down
                    ? now.AddMinutes(-_random.Next(8, 25))
                    : now.AddSeconds(-_random.Next(1, 10));

                var services = new List<ServiceInfo>(profile.Services.Length);
                for (var i = 0; i < profile.Services.Length; i++)
                {
                    var seed = profile.Services[i];
                    var status = ResolveServiceStatus(seed.BaseStatus, i, effectiveScenario);

                    // Explicit per-service override is the most specific instruction, so it wins
                    // over both the personality and any scenario override.
                    if (state.ServiceOverrides.TryGetValue(seed.Name, out var forcedStatus))
                    {
                        status = forcedStatus;
                    }

                    services.Add(new ServiceInfo(
                        seed.Name,
                        status,
                        seed.Version,
                        state.LastRestartAt[i]));
                }

                var appliance = new ApplianceInfo(
                    profile.Id,
                    profile.Name,
                    profile.Model,
                    profile.SerialNumber,
                    profile.FirmwareVersion,
                    profile.Location,
                    applianceStatus,
                    lastSeenAt);

                envelopes.Add(new Envelope<CriticalData>(
                    NightwatcherCategories.Critical,
                    profile.Id,
                    now,
                    new CriticalData(appliance, resources, services)));
            }

            return envelopes;
        }
    }

    // ------------------------------------------------------------------ medium

    public IReadOnlyList<Envelope<MediumData>>? GetMedium(string? applianceId, MockScenario scenario)
    {
        lock (_gate)
        {
            var targets = ResolveTargets(applianceId);
            if (targets is null)
            {
                return null;
            }

            var now = DateTime.UtcNow;
            var envelopes = new List<Envelope<MediumData>>(targets.Count);

            foreach (var state in targets)
            {
                var profile = state.Profile;
                EnsureCurrentDay(state, now);

                AppendSecurityEvents(state, now);

                state.AllowedCount += _random.Next(5, 41);
                state.BlockedCount += _random.Next(0, 5);
                state.FlaggedCount += _random.Next(0, 4);

                state.BytesIn += _random.Next(40_000, 600_000);
                state.BytesOut += _random.Next(15_000, 260_000);
                state.PacketsIn += _random.Next(300, 1_800);
                state.PacketsOut += _random.Next(200, 1_400);
                state.Connections = NextIntGauge(state.Connections, profile.ConnectionMin, profile.ConnectionMax, 3);

                var data = new MediumData(
                    state.SecurityEvents.ToArray(),
                    new DecisionStats(
                        state.AllowedCount,
                        state.BlockedCount,
                        state.FlaggedCount,
                        state.DayStart,
                        now),
                    new NetworkStats(
                        state.BytesIn,
                        state.BytesOut,
                        state.PacketsIn,
                        state.PacketsOut,
                        state.Connections));

                envelopes.Add(new Envelope<MediumData>(
                    NightwatcherCategories.Medium,
                    profile.Id,
                    now,
                    data));
            }

            return envelopes;
        }
    }

    // ------------------------------------------------------------------ normal

    public IReadOnlyList<Envelope<NormalData>>? GetNormal(string? applianceId, MockScenario scenario)
    {
        lock (_gate)
        {
            var targets = ResolveTargets(applianceId);
            if (targets is null)
            {
                return null;
            }

            var now = DateTime.UtcNow;
            var envelopes = new List<Envelope<NormalData>>(targets.Count);

            foreach (var state in targets)
            {
                var profile = state.Profile;
                EnsureCurrentDay(state, now);

                state.ActiveSessions = NextIntGauge(state.ActiveSessions, profile.ActiveSessionsMin, profile.ActiveSessionsMax, 2);
                state.TotalSessionsToday += _random.Next(1, 7);
                state.AverageSessionDuration = NextMetric(state.AverageSessionDuration, AverageSessionDurationRange, 30);
                state.FailedLogins = NextIntGauge(state.FailedLogins, profile.FailedLoginsMin, profile.FailedLoginsMax, 1);

                var data = new NormalData(new SessionStats(
                    state.ActiveSessions,
                    state.TotalSessionsToday,
                    state.AverageSessionDuration,
                    state.FailedLogins));

                envelopes.Add(new Envelope<NormalData>(
                    NightwatcherCategories.Normal,
                    profile.Id,
                    now,
                    data));
            }

            return envelopes;
        }
    }

    // ------------------------------------------------------------------ control (hidden tester page)

    public IReadOnlyList<ApplianceControlState> GetControlState()
    {
        lock (_gate)
        {
            return _appliances.Select(BuildControlState).ToArray();
        }
    }

    /// <summary>Sets (or clears with <c>null</c>) the persisted appliance-wide scenario override.</summary>
    public bool SetScenarioOverride(string applianceId, MockScenario? scenario)
    {
        lock (_gate)
        {
            var state = FindAppliance(applianceId);
            if (state is null)
            {
                return false;
            }

            state.ScenarioOverride = scenario;
            return true;
        }
    }

    /// <summary>Forces one service to <c>running</c>/<c>down</c>, or clears the override when <paramref name="status"/> is null.</summary>
    public bool SetServiceOverride(string applianceId, string serviceName, string? status)
    {
        lock (_gate)
        {
            var state = FindAppliance(applianceId);
            if (state is null)
            {
                return false;
            }

            var seed = state.Profile.Services.FirstOrDefault(s =>
                string.Equals(s.Name, serviceName, StringComparison.OrdinalIgnoreCase));
            if (seed is null)
            {
                return false;
            }

            if (status is null)
            {
                state.ServiceOverrides.Remove(seed.Name);
            }
            else
            {
                state.ServiceOverrides[seed.Name] = status;
            }

            return true;
        }
    }

    /// <summary>Pins CPU and/or memory to a fixed percentage (null clears that pin).</summary>
    public bool SetResourceOverrides(string applianceId, double? cpuPercent, double? memoryPercent)
    {
        lock (_gate)
        {
            var state = FindAppliance(applianceId);
            if (state is null)
            {
                return false;
            }

            state.CpuOverride = cpuPercent;
            state.MemoryOverride = memoryPercent;
            return true;
        }
    }

    /// <summary>Injects a security event at the head of the appliance's event buffer so the next medium poll returns it first.</summary>
    public SecurityEvent? InjectSecurityEvent(string applianceId, string severity)
    {
        lock (_gate)
        {
            var state = FindAppliance(applianceId);
            if (state is null)
            {
                return null;
            }

            var now = DateTime.UtcNow;
            var earliestAllowed = state.LastEventAt.AddMilliseconds(1);
            var occurredAt = now > earliestAllowed ? now : earliestAllowed;

            var evt = CreateEvent(severity, occurredAt);
            state.SecurityEvents.Insert(0, evt);
            state.LastEventAt = occurredAt;
            TrimSecurityEvents(state);
            return evt;
        }
    }

    /// <summary>Restores every appliance to its startup defaults: personality, metrics, counters and empty event buffer.</summary>
    public void ResetAll()
    {
        lock (_gate)
        {
            var now = DateTime.UtcNow;
            for (var i = 0; i < _appliances.Count; i++)
            {
                _appliances[i] = new ApplianceState(_appliances[i].Profile, now);
            }
        }
    }

    private ApplianceState? FindAppliance(string applianceId)
    {
        return _appliances.FirstOrDefault(a =>
            string.Equals(a.Profile.Id, applianceId, StringComparison.OrdinalIgnoreCase));
    }

    private static ApplianceControlState BuildControlState(ApplianceState state)
    {
        var profile = state.Profile;
        var scenario = state.ScenarioOverride ?? MockScenario.None;

        var services = new List<ServiceControlState>(profile.Services.Length);
        for (var i = 0; i < profile.Services.Length; i++)
        {
            var seed = profile.Services[i];
            var baseStatus = ResolveServiceStatus(seed.BaseStatus, i, scenario);
            var hasOverride = state.ServiceOverrides.TryGetValue(seed.Name, out var forcedStatus);

            services.Add(new ServiceControlState(
                seed.Name,
                seed.Version,
                seed.BaseStatus,
                hasOverride ? forcedStatus! : baseStatus,
                hasOverride ? forcedStatus : null));
        }

        return new ApplianceControlState(
            profile.Id,
            profile.Name,
            profile.DefaultPersonality,
            ScenarioName(state.ScenarioOverride),
            state.ScenarioOverride is { } active ? ScenarioName(active)! : profile.DefaultPersonality,
            services,
            state.CpuOverride,
            state.MemoryOverride,
            state.CpuOverride ?? state.Cpu,
            state.MemoryOverride ?? state.Memory,
            state.SecurityEvents.Count);
    }

    private static string? ScenarioName(MockScenario? scenario)
    {
        return scenario switch
        {
            MockScenario.Healthy => "healthy",
            MockScenario.Degraded => "degraded",
            MockScenario.Down => "down",
            _ => null,
        };
    }

    // ------------------------------------------------------------------ helpers

    private List<ApplianceState>? ResolveTargets(string? applianceId)
    {
        if (string.IsNullOrWhiteSpace(applianceId))
        {
            return _appliances;
        }

        var match = _appliances.FirstOrDefault(a =>
            string.Equals(a.Profile.Id, applianceId.Trim(), StringComparison.OrdinalIgnoreCase));

        return match is null ? null : new List<ApplianceState> { match };
    }

    private static void EnsureCurrentDay(ApplianceState state, DateTime now)
    {
        if (state.DayStart == now.Date)
        {
            return;
        }

        // New UTC day: day-scoped counters restart. Network totals and uptime keep running.
        state.DayStart = now.Date;
        state.AllowedCount = 0;
        state.BlockedCount = 0;
        state.FlaggedCount = 0;
        state.TotalSessionsToday = 0;
    }

    private static long UptimeSeconds(ApplianceState state, DateTime now)
    {
        var seconds = (now - state.BootTime).TotalSeconds;
        return seconds < 0 ? 0 : (long)seconds;
    }

    private static string ResolveServiceStatus(string personalityStatus, int serviceIndex, MockScenario scenario)
    {
        return scenario switch
        {
            MockScenario.Healthy => ServiceStatuses.Running,
            MockScenario.Degraded => serviceIndex == 1 ? ServiceStatuses.Degraded : ServiceStatuses.Running,
            MockScenario.Down => ServiceStatuses.Down,
            _ => personalityStatus,
        };
    }

    private static ResourceProfile ScenarioResources(MockScenario scenario)
    {
        return scenario switch
        {
            MockScenario.Healthy => ScenarioHealthyResources,
            MockScenario.Degraded => ScenarioDegradedResources,
            MockScenario.Down => ScenarioDownResources,
            _ => ScenarioHealthyResources,
        };
    }

    private double NextCpu(ApplianceState state)
    {
        var profile = state.Profile;
        if (profile.SpikeChance > 0 && _random.NextDouble() < profile.SpikeChance)
        {
            return SampleRange(profile.SpikeCpu);
        }

        return NextMetric(state.Cpu, profile.Resources.Cpu, profile.CpuStep);
    }

    /// <summary>Random walk clamped to the range; always moves by at least 0.1 so every call differs.</summary>
    private double NextMetric(double current, Range range, double maxStep)
    {
        var next = current + (_random.NextDouble() * 2 - 1) * maxStep;
        next = Math.Clamp(next, range.Min, range.Max);

        var rounded = Math.Round(next, 1);
        if (Math.Abs(rounded - current) < 0.1)
        {
            var nudged = current + 0.5 <= range.Max ? current + 0.5 : current - 0.5;
            rounded = Math.Round(Math.Clamp(nudged, range.Min, range.Max), 1);
        }

        return rounded;
    }

    private double SampleRange(Range range)
    {
        return Math.Round(range.Min + _random.NextDouble() * (range.Max - range.Min), 1);
    }

    private int NextIntGauge(int current, int min, int max, int maxStep)
    {
        var next = Math.Clamp(current + _random.Next(-maxStep, maxStep + 1), min, max);
        if (next == current)
        {
            next = Math.Clamp(current + (current + 1 <= max ? 1 : -1), min, max);
        }

        return next;
    }

    private void AppendSecurityEvents(ApplianceState state, DateTime now)
    {
        var profile = state.Profile.Events;
        if (profile.Chance <= 0 || _random.NextDouble() >= profile.Chance)
        {
            return;
        }

        var count = _random.Next(profile.MinPerPoll, profile.MaxPerPoll + 1);

        // Timestamps are strictly increasing across polls so the newest-first list stays sorted
        // even when a poll adds several events within the same clock tick.
        var earliestAllowedNewest = state.LastEventAt.AddMilliseconds(count);
        var newest = now > earliestAllowedNewest ? now : earliestAllowedNewest;

        // Generate oldest-to-newest and insert each at the head so the list stays newest-first.
        for (var i = 0; i < count; i++)
        {
            var roll = _random.NextDouble();
            string severity;

            if (roll < profile.LowWeight)
            {
                severity = EventSeverities.Low;
            }
            else if (roll < profile.LowWeight + profile.MediumWeight)
            {
                severity = EventSeverities.Medium;
            }
            else
            {
                severity = EventSeverities.High;
            }

            var occurredAt = newest.AddMilliseconds(-(count - 1 - i));
            state.SecurityEvents.Insert(0, CreateEvent(severity, occurredAt));
        }

        state.LastEventAt = newest;
        TrimSecurityEvents(state);
    }

    private SecurityEvent CreateEvent(string severity, DateTime occurredAt)
    {
        var pool = severity switch
        {
            EventSeverities.Low => LowEvents,
            EventSeverities.Medium => MediumEvents,
            _ => HighEvents,
        };

        var template = pool[_random.Next(pool.Length)];
        return new SecurityEvent(
            Guid.NewGuid().ToString("N"),
            template.Type,
            severity,
            template.Message,
            NextSourceIp(),
            occurredAt);
    }

    private static void TrimSecurityEvents(ApplianceState state)
    {
        if (state.SecurityEvents.Count > MaxSecurityEvents)
        {
            state.SecurityEvents.RemoveRange(MaxSecurityEvents, state.SecurityEvents.Count - MaxSecurityEvents);
        }
    }

    private string NextSourceIp()
    {
        return $"{_random.Next(10, 223)}.{_random.Next(0, 256)}.{_random.Next(0, 256)}.{_random.Next(1, 255)}";
    }

    // ------------------------------------------------------------------ profiles & state

    private sealed record Range(double Min, double Max);

    private sealed record ResourceProfile(Range Cpu, Range Memory, Range Disk, Range Temperature);

    private sealed class ServiceSeed
    {
        public required string Name { get; init; }
        public required string Version { get; init; }
        public required string BaseStatus { get; init; }
        public required TimeSpan RestartedAgo { get; init; }
    }

    private sealed class EventProfile
    {
        public required double Chance { get; init; }
        public required int MinPerPoll { get; init; }
        public required int MaxPerPoll { get; init; }
        public required double LowWeight { get; init; }
        public required double MediumWeight { get; init; }
        public required double HighWeight { get; init; }
    }

    private sealed class ApplianceProfile
    {
        public required string Id { get; init; }
        public required string Name { get; init; }
        public required string DefaultPersonality { get; init; }
        public required string Model { get; init; }
        public required string SerialNumber { get; init; }
        public required string FirmwareVersion { get; init; }
        public required string Location { get; init; }
        public required ResourceProfile Resources { get; init; }
        public required double CpuStep { get; init; }
        public required double MemoryStep { get; init; }
        public required double DiskStep { get; init; }
        public required double TemperatureStep { get; init; }
        public required double SpikeChance { get; init; }
        public required Range SpikeCpu { get; init; }
        public required double InitialCpu { get; init; }
        public required double InitialMemory { get; init; }
        public required double InitialDisk { get; init; }
        public required double InitialTemperature { get; init; }
        public required TimeSpan UptimeBeforeStart { get; init; }
        public required int ConnectionMin { get; init; }
        public required int ConnectionMax { get; init; }
        public required int ActiveSessionsMin { get; init; }
        public required int ActiveSessionsMax { get; init; }
        public required int FailedLoginsMin { get; init; }
        public required int FailedLoginsMax { get; init; }
        public required long InitialSessionsToday { get; init; }
        public required EventProfile Events { get; init; }
        public required ServiceSeed[] Services { get; init; }
    }

    private sealed class ApplianceState
    {
        public ApplianceState(ApplianceProfile profile, DateTime now)
        {
            Profile = profile;
            Cpu = profile.InitialCpu;
            Memory = profile.InitialMemory;
            Disk = profile.InitialDisk;
            Temperature = profile.InitialTemperature;
            BootTime = now - profile.UptimeBeforeStart;
            Connections = (profile.ConnectionMin + profile.ConnectionMax) / 2;
            ActiveSessions = (profile.ActiveSessionsMin + profile.ActiveSessionsMax) / 2;
            FailedLogins = (profile.FailedLoginsMin + profile.FailedLoginsMax) / 2;
            AverageSessionDuration = 420;
            DayStart = now.Date;
            TotalSessionsToday = profile.InitialSessionsToday;
            LastRestartAt = profile.Services.Select(s => now - s.RestartedAgo).ToArray();
        }

        public ApplianceProfile Profile { get; }

        // critical
        public double Cpu { get; set; }
        public double Memory { get; set; }
        public double Disk { get; set; }
        public double Temperature { get; set; }
        public DateTime BootTime { get; }
        public DateTime[] LastRestartAt { get; }

        // persistent tester overrides (control page); null / absent = built-in default
        public MockScenario? ScenarioOverride { get; set; }
        public Dictionary<string, string> ServiceOverrides { get; } = new(StringComparer.OrdinalIgnoreCase);
        public double? CpuOverride { get; set; }
        public double? MemoryOverride { get; set; }

        // medium
        public DateTime DayStart { get; set; }
        public long AllowedCount { get; set; }
        public long BlockedCount { get; set; }
        public long FlaggedCount { get; set; }
        public long BytesIn { get; set; }
        public long BytesOut { get; set; }
        public long PacketsIn { get; set; }
        public long PacketsOut { get; set; }
        public int Connections { get; set; }
        public List<SecurityEvent> SecurityEvents { get; } = new();
        public DateTime LastEventAt { get; set; } = DateTime.MinValue;

        // normal
        public int ActiveSessions { get; set; }
        public long TotalSessionsToday { get; set; }
        public double AverageSessionDuration { get; set; }
        public int FailedLogins { get; set; }
    }

    private static readonly ResourceProfile ScenarioHealthyResources =
        new(new Range(20, 55), new Range(35, 60), new Range(40, 60), new Range(36, 52));

    private static readonly ResourceProfile ScenarioDegradedResources =
        new(new Range(60, 85), new Range(66, 84), new Range(60, 75), new Range(55, 68));

    private static readonly ResourceProfile ScenarioDownResources =
        new(new Range(85, 98), new Range(88, 97), new Range(88, 96), new Range(70, 82));

    private static readonly (string Type, string Message)[] LowEvents =
    {
        ("login_success", "Operator signed in from a trusted workstation."),
        ("config_read", "Configuration snapshot fetched by the policy engine."),
        ("session_refresh", "Monitoring session token refreshed."),
    };

    private static readonly (string Type, string Message)[] MediumEvents =
    {
        ("failed_login", "Repeated failed login attempts detected for the operator account."),
        ("config_change", "Service configuration changed outside the maintenance window."),
        ("rate_limit_exceeded", "Request rate exceeded the configured threshold."),
    };

    private static readonly (string Type, string Message)[] HighEvents =
    {
        ("brute_force_detected", "Multiple failed authentication attempts from a single source."),
        ("unauthorized_access_attempt", "Access attempt to a restricted service endpoint was rejected."),
        ("malware_signature_match", "Suspicious payload matched a known malware signature."),
    };

    // Appliance A - healthy: CPU 20-55%, all services running, rare low-severity events.
    private static readonly ApplianceProfile ApplianceA = new()
    {
        Id = "appliance-a",
        Name = "North Wing Gateway",
        DefaultPersonality = "healthy",
        Model = "Gateman Edge GX-100",
        SerialNumber = "GM-AX100-0001",
        FirmwareVersion = "4.2.1",
        Location = "Building A - Server Room 1",
        Resources = new ResourceProfile(new Range(20, 55), new Range(38, 62), new Range(40, 55), new Range(38, 52)),
        CpuStep = 7,
        MemoryStep = 4,
        DiskStep = 0.6,
        TemperatureStep = 2.5,
        SpikeChance = 0,
        SpikeCpu = new Range(0, 0),
        InitialCpu = 34,
        InitialMemory = 49,
        InitialDisk = 47,
        InitialTemperature = 43,
        UptimeBeforeStart = TimeSpan.FromDays(12) + TimeSpan.FromHours(5),
        ConnectionMin = 3,
        ConnectionMax = 18,
        ActiveSessionsMin = 2,
        ActiveSessionsMax = 8,
        FailedLoginsMin = 0,
        FailedLoginsMax = 2,
        InitialSessionsToday = 124,
        Events = new EventProfile { Chance = 0.15, MinPerPoll = 1, MaxPerPoll = 1, LowWeight = 1.0, MediumWeight = 0, HighWeight = 0 },
        Services = new[]
        {
            new ServiceSeed { Name = "gateway-agent", Version = "2.4.1", BaseStatus = ServiceStatuses.Running, RestartedAgo = TimeSpan.FromDays(3) },
            new ServiceSeed { Name = "telemetry-relay", Version = "1.8.0", BaseStatus = ServiceStatuses.Running, RestartedAgo = TimeSpan.FromDays(9) + TimeSpan.FromHours(2) },
            new ServiceSeed { Name = "policy-engine", Version = "3.1.2", BaseStatus = ServiceStatuses.Running, RestartedAgo = TimeSpan.FromDays(1) + TimeSpan.FromHours(4) },
        },
    };

    // Appliance B - degraded: CPU 60-85% with occasional spikes above 90%, telemetry-relay degraded.
    private static readonly ApplianceProfile ApplianceB = new()
    {
        Id = "appliance-b",
        Name = "East Wing Controller",
        DefaultPersonality = "degraded",
        Model = "Gateman Edge GX-200",
        SerialNumber = "GM-BX200-0002",
        FirmwareVersion = "4.1.7",
        Location = "Building B - Floor 2 IDF",
        Resources = new ResourceProfile(new Range(60, 85), new Range(66, 84), new Range(62, 74), new Range(55, 68)),
        CpuStep = 8,
        MemoryStep = 5,
        DiskStep = 0.8,
        TemperatureStep = 3,
        SpikeChance = 0.15,
        SpikeCpu = new Range(90, 98.5),
        InitialCpu = 72,
        InitialMemory = 75,
        InitialDisk = 68,
        InitialTemperature = 61,
        UptimeBeforeStart = TimeSpan.FromDays(4) + TimeSpan.FromHours(3),
        ConnectionMin = 15,
        ConnectionMax = 55,
        ActiveSessionsMin = 6,
        ActiveSessionsMax = 20,
        FailedLoginsMin = 0,
        FailedLoginsMax = 6,
        InitialSessionsToday = 341,
        Events = new EventProfile { Chance = 0.6, MinPerPoll = 1, MaxPerPoll = 1, LowWeight = 0.25, MediumWeight = 0.75, HighWeight = 0 },
        Services = new[]
        {
            new ServiceSeed { Name = "gateway-agent", Version = "2.4.1", BaseStatus = ServiceStatuses.Running, RestartedAgo = TimeSpan.FromDays(2) },
            new ServiceSeed { Name = "telemetry-relay", Version = "1.7.3", BaseStatus = ServiceStatuses.Degraded, RestartedAgo = TimeSpan.FromDays(6) },
            new ServiceSeed { Name = "policy-engine", Version = "3.1.2", BaseStatus = ServiceStatuses.Running, RestartedAgo = TimeSpan.FromHours(12) },
        },
    };

    // Appliance C - critical: policy-engine down, memory above 85%, frequent high-severity events.
    private static readonly ApplianceProfile ApplianceC = new()
    {
        Id = "appliance-c",
        Name = "South Wing Core",
        DefaultPersonality = "critical",
        Model = "Gateman Core GC-500",
        SerialNumber = "GM-CX500-0003",
        FirmwareVersion = "4.0.9",
        Location = "Building C - Data Hall",
        Resources = new ResourceProfile(new Range(74, 92), new Range(86, 97), new Range(88, 95), new Range(66, 80)),
        CpuStep = 6,
        MemoryStep = 3,
        DiskStep = 0.8,
        TemperatureStep = 3,
        SpikeChance = 0,
        SpikeCpu = new Range(0, 0),
        InitialCpu = 83,
        InitialMemory = 91,
        InitialDisk = 91,
        InitialTemperature = 72,
        UptimeBeforeStart = TimeSpan.FromDays(9) + TimeSpan.FromHours(14),
        ConnectionMin = 40,
        ConnectionMax = 110,
        ActiveSessionsMin = 10,
        ActiveSessionsMax = 35,
        FailedLoginsMin = 3,
        FailedLoginsMax = 15,
        InitialSessionsToday = 518,
        Events = new EventProfile { Chance = 0.95, MinPerPoll = 1, MaxPerPoll = 3, LowWeight = 0, MediumWeight = 0.25, HighWeight = 0.75 },
        Services = new[]
        {
            new ServiceSeed { Name = "gateway-agent", Version = "2.3.9", BaseStatus = ServiceStatuses.Running, RestartedAgo = TimeSpan.FromDays(21) },
            new ServiceSeed { Name = "telemetry-relay", Version = "1.7.1", BaseStatus = ServiceStatuses.Running, RestartedAgo = TimeSpan.FromDays(8) },
            new ServiceSeed { Name = "policy-engine", Version = "3.0.8", BaseStatus = ServiceStatuses.Down, RestartedAgo = TimeSpan.FromDays(14) },
        },
    };
}
