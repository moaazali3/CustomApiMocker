namespace MochApi.Nightwatcher;

/// <summary>
/// Wire contract for the hidden Gateman mock consumed by Nightwatcher.
/// Property names are serialized camelCase by the default MVC JSON options.
/// String values (category, status, severity) are plain strings so the exact
/// lowercase wire values are guaranteed regardless of serializer configuration.
/// </summary>
public static class NightwatcherCategories
{
    public const string Critical = "critical";
    public const string Medium = "medium";
    public const string Normal = "normal";
}

public static class ApplianceStatuses
{
    public const string Online = "online";
    public const string Offline = "offline";
}

public static class ServiceStatuses
{
    public const string Running = "running";
    public const string Degraded = "degraded";
    public const string Down = "down";
}

public static class EventSeverities
{
    public const string Low = "low";
    public const string Medium = "medium";
    public const string High = "high";
}

/// <summary>Optional per-request state override selected with <c>?scenario=</c>.</summary>
public enum MockScenario
{
    None,
    Healthy,
    Degraded,
    Down,
}

/// <summary>Common envelope returned for every appliance, in every category.</summary>
public sealed record Envelope<TData>(
    string Category,
    string ApplianceId,
    DateTime Timestamp,
    TData Data);

// ----- critical -----

public sealed record CriticalData(
    ApplianceInfo Appliance,
    ResourceSnapshot Resources,
    IReadOnlyList<ServiceInfo> Services);

public sealed record ApplianceInfo(
    string ApplianceId,
    string Name,
    string Model,
    string SerialNumber,
    string FirmwareVersion,
    string Location,
    string Status,
    DateTime LastSeenAt);

public sealed record ResourceSnapshot(
    double CpuPercent,
    double MemoryPercent,
    double DiskPercent,
    double TemperatureCelsius,
    long UptimeSeconds);

public sealed record ServiceInfo(
    string Name,
    string Status,
    string Version,
    DateTime LastRestartAt);

// ----- medium -----

public sealed record MediumData(
    IReadOnlyList<SecurityEvent> SecurityEvents,
    DecisionStats DecisionStats,
    NetworkStats NetworkStats);

public sealed record SecurityEvent(
    string EventId,
    string Type,
    string Severity,
    string Message,
    string SourceIp,
    DateTime OccurredAt);

public sealed record DecisionStats(
    long AllowedCount,
    long BlockedCount,
    long FlaggedCount,
    DateTime PeriodStart,
    DateTime PeriodEnd);

public sealed record NetworkStats(
    long BytesIn,
    long BytesOut,
    long PacketsIn,
    long PacketsOut,
    int ActiveConnections);

// ----- normal -----

public sealed record NormalData(SessionStats SessionStats);

public sealed record SessionStats(
    int ActiveSessions,
    long TotalSessionsToday,
    double AverageSessionDurationSeconds,
    int FailedLoginAttempts);
