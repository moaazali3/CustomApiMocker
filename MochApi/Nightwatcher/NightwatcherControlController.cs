using Microsoft.AspNetCore.Mvc;
using MochApi.Nightwatcher;

namespace MochApi.Controllers;

/// <summary>
/// Hidden tester control surface for the Gateman mock. Everything (the page and its small JSON API)
/// lives under one unguessable base path; nothing links to it from the main UI or Swagger.
/// </summary>
[ApiController]
[Route(NightwatcherControlRoutes.Base)]
[ApiExplorerSettings(IgnoreApi = true)]
public class NightwatcherControlController : ControllerBase
{
    private readonly GatemanMockService _gateman;
    private readonly IWebHostEnvironment _environment;

    public NightwatcherControlController(GatemanMockService gateman, IWebHostEnvironment environment)
    {
        _gateman = gateman;
        _environment = environment;
    }

    /// <summary>GET /nw-control-9f3a7c — the single static control page with AGENTS.md rendered as its API Reference.</summary>
    [HttpGet]
    public IActionResult GetPage()
    {
        var pagePath = Path.Combine(_environment.ContentRootPath, NightwatcherControlRoutes.PageRelativePath);
        if (!System.IO.File.Exists(pagePath))
        {
            return NotFound(new { error = "Control page file is missing." });
        }

        var page = NightwatcherApiReference.RenderPage(System.IO.File.ReadAllText(pagePath));
        Response.Headers.CacheControl = "no-store";
        return Content(page, "text/html; charset=utf-8");
    }

    [HttpGet("api/state")]
    public IActionResult GetState()
    {
        return Ok(Snapshot());
    }

    [HttpPost("api/reset")]
    public IActionResult ResetAll()
    {
        _gateman.ResetAll();
        return Ok(Snapshot());
    }

    [HttpPost("api/appliances/{applianceId}/scenario")]
    public IActionResult SetScenario(string applianceId, [FromBody] ScenarioRequest request)
    {
        var raw = request.Scenario?.Trim().ToLowerInvariant();
        MockScenario? scenario;

        switch (raw)
        {
            case "healthy":
                scenario = MockScenario.Healthy;
                break;
            case "degraded":
                scenario = MockScenario.Degraded;
                break;
            case "down":
                scenario = MockScenario.Down;
                break;
            case null or "" or "default":
                scenario = null;
                break;
            default:
                return BadRequest(new
                {
                    error = $"Unknown scenario '{request.Scenario}'. Valid values: healthy, degraded, down, default.",
                });
        }

        if (!_gateman.SetScenarioOverride(applianceId, scenario))
        {
            return ApplianceNotFound(applianceId);
        }

        return Ok(Snapshot());
    }

    [HttpPost("api/appliances/{applianceId}/services/{serviceName}/override")]
    public IActionResult SetServiceOverride(string applianceId, string serviceName, [FromBody] ServiceOverrideRequest request)
    {
        var raw = request.Status?.Trim().ToLowerInvariant();
        string? status;

        switch (raw)
        {
            case "down":
                status = ServiceStatuses.Down;
                break;
            case "up" or "running":
                status = ServiceStatuses.Running;
                break;
            case null or "" or "default" or "auto":
                status = null;
                break;
            default:
                return BadRequest(new
                {
                    error = $"Unknown service status '{request.Status}'. Valid values: down, running, default.",
                });
        }

        if (!_gateman.SetServiceOverride(applianceId, serviceName, status))
        {
            return NotFound(new { error = $"Appliance '{applianceId}' or service '{serviceName}' not found." });
        }

        return Ok(Snapshot());
    }

    [HttpPost("api/appliances/{applianceId}/resources")]
    public IActionResult SetResources(string applianceId, [FromBody] ResourceOverrideRequest request)
    {
        if (!IsValidPercent(request.CpuPercent))
        {
            return BadRequest(new { error = "cpuPercent must be between 0 and 100, or null to clear." });
        }

        if (!IsValidPercent(request.MemoryPercent))
        {
            return BadRequest(new { error = "memoryPercent must be between 0 and 100, or null to clear." });
        }

        var cpu = RoundPercent(request.CpuPercent);
        var memory = RoundPercent(request.MemoryPercent);

        if (!_gateman.SetResourceOverrides(applianceId, cpu, memory))
        {
            return ApplianceNotFound(applianceId);
        }

        return Ok(Snapshot());
    }

    [HttpPost("api/appliances/{applianceId}/events")]
    public IActionResult InjectEvent(string applianceId, [FromBody] InjectEventRequest request)
    {
        var severity = request.Severity?.Trim().ToLowerInvariant();
        if (severity is not (EventSeverities.Low or EventSeverities.Medium or EventSeverities.High))
        {
            return BadRequest(new { error = $"Unknown severity '{request.Severity}'. Valid values: low, medium, high." });
        }

        var injected = _gateman.InjectSecurityEvent(applianceId, severity);
        if (injected is null)
        {
            return ApplianceNotFound(applianceId);
        }

        return Ok(new
        {
            injectedEvent = injected,
            appliances = _gateman.GetControlState(),
            generatedAt = DateTime.UtcNow,
        });
    }

    private object Snapshot()
    {
        return new
        {
            appliances = _gateman.GetControlState(),
            generatedAt = DateTime.UtcNow,
        };
    }

    private NotFoundObjectResult ApplianceNotFound(string applianceId)
    {
        return NotFound(new { error = $"Appliance '{applianceId}' not found." });
    }

    private static bool IsValidPercent(double? value)
    {
        return value is null || (!double.IsNaN(value.Value) && value.Value >= 0 && value.Value <= 100);
    }

    private static double? RoundPercent(double? value)
    {
        return value is null ? null : Math.Round(value.Value, 1);
    }
}
