using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using MochApi.Nightwatcher;

namespace MochApi.Controllers;

/// <summary>
/// Hidden Gateman stand-in for the Nightwatcher dashboard.
/// Not linked from the mocker UI and excluded from Swagger (ApiExplorerSettings).
/// </summary>
[ApiController]
[Route("api/mock/nightwatcher")]
[EnableCors("Nightwatcher")]
[ApiExplorerSettings(IgnoreApi = true)]
public class NightwatcherController : ControllerBase
{
    private readonly GatemanMockService _gateman;

    public NightwatcherController(GatemanMockService gateman)
    {
        _gateman = gateman;
    }

    [HttpGet("critical")]
    public IActionResult GetCritical([FromQuery] string? applianceId, [FromQuery] string? scenario)
    {
        return Respond(applianceId, scenario, (id, parsed) => _gateman.GetCritical(id, parsed));
    }

    [HttpGet("medium")]
    public IActionResult GetMedium([FromQuery] string? applianceId, [FromQuery] string? scenario)
    {
        return Respond(applianceId, scenario, (id, parsed) => _gateman.GetMedium(id, parsed));
    }

    [HttpGet("normal")]
    public IActionResult GetNormal([FromQuery] string? applianceId, [FromQuery] string? scenario)
    {
        return Respond(applianceId, scenario, (id, parsed) => _gateman.GetNormal(id, parsed));
    }

    private IActionResult Respond<T>(
        string? applianceId,
        string? scenario,
        Func<string?, MockScenario, IReadOnlyList<Envelope<T>>?> fetch)
    {
        if (!TryParseScenario(scenario, out var parsed))
        {
            return BadRequest(new
            {
                error = $"Unknown scenario '{scenario}'. Valid values: healthy, degraded, down.",
            });
        }

        var envelopes = fetch(applianceId, parsed);
        if (envelopes is null)
        {
            return NotFound(new { error = $"Appliance '{applianceId}' not found." });
        }

        return Ok(envelopes);
    }

    private static bool TryParseScenario(string? raw, out MockScenario scenario)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            scenario = MockScenario.None;
            return true;
        }

        switch (raw.Trim().ToLowerInvariant())
        {
            case "healthy":
                scenario = MockScenario.Healthy;
                return true;
            case "degraded":
                scenario = MockScenario.Degraded;
                return true;
            case "down":
                scenario = MockScenario.Down;
                return true;
            default:
                scenario = MockScenario.None;
                return false;
        }
    }
}
