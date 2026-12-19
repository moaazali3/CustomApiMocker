# Custom API Mocker

A lightweight, fully-functional Custom API Mocker built with a **.NET Core** backend and a sleek, modern **Vanilla HTML/CSS/JS** frontend. It allows developers to instantly spin up mock API endpoints with custom JSON responses to simulate real-world backend behavior for frontend development.

## 🚀 Features

*   **Instant Mock Generation:** Paste any valid JSON payload and get an instant, unique Mock ID and URL.
*   **Dynamic Response Simulation:** Test how your application handles different server states by appending query parameters directly to your generated URL:
    *   `status`: Simulate any HTTP status code (e.g., `200`, `404`, `500`).
    *   `delay`: Simulate network latency or slow server responses in milliseconds (e.g., `2000` for a 2-second delay).
*   **Built-in Test Client:** An on-page testing tool to quickly fire requests to your generated endpoint and inspect the raw response and actual status code.
*   **Modern UI:** A beautiful, responsive "Glassmorphism" dark-mode interface that is clean and user-friendly.

## 🛠️ Technology Stack

*   **Backend:** .NET Core Web API
    *   Utilizes `IMemoryCache` to store mock payloads in-memory.
    *   Payloads are automatically set to expire after 24 hours.
*   **Frontend:** Vanilla HTML, CSS, and JavaScript (No external frameworks or libraries needed).
    *   Served directly from the `wwwroot` directory via .NET static file serving.

## 📦 Getting Started

### Prerequisites
*   [.NET SDK](https://dotnet.microsoft.com/download) (Version 6.0 or higher recommended)

### Running Locally

1.  Clone this repository.
2.  Navigate to the project directory:
    ```bash
    cd MochApi/MochApi
    ```
3.  Ensure your `Program.cs` is configured to serve static files. You should have these lines before `app.Run()`:
    ```csharp
    app.UseDefaultFiles();
    app.UseStaticFiles();
    ```
4.  Run the application:
    ```bash
    dotnet run
    ```
5.  Open your browser and navigate to the local server URL (e.g., `http://localhost:5000` or `https://localhost:5001` based on your launch settings). You will see the Custom API Mocker interface.

## 💡 How to Use

1.  **Enter JSON:** Type or paste your desired JSON payload into the "JSON Payload" textarea.
2.  **Generate:** Click the **Generate Mock API** button. The system will create a unique endpoint for you.
3.  **Copy URL:** Use the copy button next to the generated URL to use it in your frontend application.
4.  **Test Endpoint:** 
    *   Use the **Test Control** section below the URL to simulate different scenarios. 
    *   Enter a **Status Code** (e.g., `500`) and a **Delay** (e.g., `1500`).
    *   Click **Test Endpoint** to see the result right on the page.
    *   *Pro Tip:* You can also test this manually in your browser or Postman using query parameters: `https://localhost:5001/api/Mock/{mock-id}?status=500&delay=1500`

## 📂 Project Structure

*   `Controllers/MockController.cs`: The core API logic handling `PUT` requests to create mocks and `GET` requests to retrieve them.
*   `Nightwatcher/`: Hidden Gateman stand-in for the Nightwatcher monitoring dashboard (see below).
    *   `NightwatcherController.cs`: The three hidden `GET` endpoints.
    *   `GatemanMockService.cs`: In-memory generator registered as a DI singleton.
    *   `NightwatcherModels.cs`: Wire-contract DTOs.
*   `wwwroot/`: Contains the frontend assets.
    *   `index.html`: The main user interface.
    *   `style.css`: Glassmorphism styling and dark mode theme.
    *   `app.js`: Frontend logic, JSON validation, and API interaction.
*   `MochApi.Tests/`: xUnit integration tests (`dotnet test` from the repo root).

## 🕵️ Hidden mock: Gateman feed for Nightwatcher (temporary)

> **Branch-only and temporary.** This lives on `feature/nightwatcher-mock` only and is meant to be removed once the real Gateman service exists. It is **not** referenced anywhere in the mocker UI (`wwwroot/` is unchanged) and is excluded from Swagger via `[ApiExplorerSettings(IgnoreApi = true)]`.

These endpoints simulate **Gateman**, an appliance monitoring service, so the separate **Nightwatcher** dashboard can develop against a stable contract before the real service exists. All endpoints are `GET`, return `application/json`, and **always return a JSON array of envelopes** (one per appliance; one element when filtered).

| Endpoint | Category | Typical pull rate |
| --- | --- | --- |
| `GET /api/mock/nightwatcher/critical` | `critical` | fastest |
| `GET /api/mock/nightwatcher/medium` | `medium` | medium |
| `GET /api/mock/nightwatcher/normal` | `normal` | slowest |

### Envelope

```json
{
  "category": "critical | medium | normal",
  "applianceId": "string",
  "timestamp": "UTC ISO-8601",
  "data": { }
}
```

### Query parameters

| Parameter | Values | Behavior |
| --- | --- | --- |
| `applianceId` | `appliance-a`, `appliance-b`, `appliance-c` (case-insensitive) | Returns the array with only that appliance. Unknown id → `404` with `{ "error": "Appliance '<id>' not found." }`. Omit it to get all three. |
| `scenario` | `healthy`, `degraded`, `down` | One-request override that forces every (or the filtered) appliance into that state. See the scenario table. Unknown value → `400` with `{ "error": "..." }`. Does not persist into later requests. |

### Appliances (fixed personalities)

All three exist on every request, in this order: `appliance-a`, `appliance-b`, `appliance-c`. An appliance never switches personality; its values just move inside its range on every call.

| Id | Name | Personality | CPU % | Memory % | Disk % | Temp °C | Services | Security events |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `appliance-a` | North Wing Gateway | healthy | 20–55 | 38–62 | 40–55 | 38–52 | all `running` | ~15% chance per poll of one `low` event |
| `appliance-b` | East Wing Controller | degraded | 60–85, with ~15% chance per poll of a spike to 90–98.5 | 66–84 | 62–74 | 55–68 | `telemetry-relay` is `degraded`, the other two `running` | ~60% chance per poll of one event (`low` or `medium`) |
| `appliance-c` | South Wing Core | critical | 74–92 | 86–97 | 88–95 | 66–80 | `policy-engine` is `down`, the other two `running` | ~95% chance per poll of 1–3 events (`medium` or `high`) |

Full service names/versions and model/serial/location metadata are fixed per appliance and returned in the `critical` payload.

### `scenario` overrides

| Scenario | Appliance `status` | Service statuses (every appliance) | `critical` resource ranges (CPU / mem / disk / temp) |
| --- | --- | --- | --- |
| `healthy` | `online` | all `running` | 20–55 / 35–60 / 40–60 / 36–52 |
| `degraded` | `online` | second service `degraded`, others `running` | 60–85 / 66–84 / 60–75 / 55–68 |
| `down` | `offline` | all `down` | 85–98 / 88–97 / 88–96 / 70–82 |

`scenario` is accepted by all three endpoints (it is validated everywhere), but it only changes the `critical` payload. Overrides are applied per request and never modify an appliance's stored personality.

### State, counters and timestamps

* Everything is **in-memory only** (no database, no persistence); all state resets when the app restarts, which is expected for this mock.
* Each appliance keeps its own counters, updated on every `medium` / `normal` poll that includes it:
  * `decisionStats.allowedCount`, `blockedCount`, `flaggedCount` and `sessionStats.totalSessionsToday` only ever increase, and reset at **00:00 UTC** (`decisionStats.periodStart` is that UTC midnight, `periodEnd` is the envelope timestamp).
  * `networkStats.bytesIn`, `bytesOut`, `packetsIn`, `packetsOut` only ever increase for the lifetime of the process.
  * `activeConnections`, `activeSessions`, `failedLoginAttempts` and `averageSessionDurationSeconds` are gauges: they drift within personality ranges.
* `securityEvents` is a rolling buffer of the **20 most recent** events per appliance, newest first (`occurredAt` descending). Fewer than 20 are returned until enough events have occurred. Items are never dropped except by the 20-item cap.
* All timestamps are UTC ISO-8601 with a `Z` suffix. `services[].lastRestartAt` is fixed for the life of the process; `uptimeSeconds` increases in real time from a simulated boot time.

### CORS

The three endpoints are decorated with `[EnableCors("Nightwatcher")]` (allow any origin, method and header) so Nightwatcher's frontend and backend can call them cross-origin during development. The existing mocker endpoints keep their original CORS behavior.

### Example responses (full shape, trimmed to one appliance via `?applianceId=`)

`GET /api/mock/nightwatcher/critical?applianceId=appliance-b`

```json
[
  {
    "category": "critical",
    "applianceId": "appliance-b",
    "timestamp": "2026-12-19T19:46:35.1605027Z",
    "data": {
      "appliance": {
        "applianceId": "appliance-b",
        "name": "East Wing Controller",
        "model": "Gateman Edge GX-200",
        "serialNumber": "GM-BX200-0002",
        "firmwareVersion": "4.1.7",
        "location": "Building B - Floor 2 IDF",
        "status": "online",
        "lastSeenAt": "2026-12-19T19:46:33.1605027Z"
      },
      "resources": {
        "cpuPercent": 72.7,
        "memoryPercent": 75.9,
        "diskPercent": 67.7,
        "temperatureCelsius": 62.9,
        "uptimeSeconds": 356400
      },
      "services": [
        {
          "name": "gateway-agent",
          "status": "running",
          "version": "2.4.1",
          "lastRestartAt": "2026-12-17T19:46:34.9763264Z"
        },
        {
          "name": "telemetry-relay",
          "status": "degraded",
          "version": "1.7.3",
          "lastRestartAt": "2026-12-13T19:46:34.9763264Z"
        },
        {
          "name": "policy-engine",
          "status": "running",
          "version": "3.1.2",
          "lastRestartAt": "2026-12-19T07:46:34.9763264Z"
        }
      ]
    }
  }
]
```

`GET /api/mock/nightwatcher/medium?applianceId=appliance-b` (the example shows 3 of its events; up to 20 may be returned)

```json
[
  {
    "category": "medium",
    "applianceId": "appliance-b",
    "timestamp": "2026-12-19T19:46:35.2913895Z",
    "data": {
      "securityEvents": [
        {
          "eventId": "7624103dc0474c1f8ca2489201bb53f0",
          "type": "rate_limit_exceeded",
          "severity": "medium",
          "message": "Request rate exceeded the configured threshold.",
          "sourceIp": "203.0.113.42",
          "occurredAt": "2026-12-19T19:46:35.2913895Z"
        },
        {
          "eventId": "06df4b09a7954b99b184b1b7992323c5",
          "type": "failed_login",
          "severity": "medium",
          "message": "Repeated failed login attempts detected for the operator account.",
          "sourceIp": "198.51.100.17",
          "occurredAt": "2026-12-19T19:46:35.1499793Z"
        },
        {
          "eventId": "4a547429c5b5464ea620d16eb598c01f",
          "type": "login_success",
          "severity": "low",
          "message": "Operator signed in from a trusted workstation.",
          "sourceIp": "198.51.100.23",
          "occurredAt": "2026-12-19T19:46:35.1184498Z"
        }
      ],
      "decisionStats": {
        "allowedCount": 418,
        "blockedCount": 29,
        "flaggedCount": 13,
        "periodStart": "2026-12-19T00:00:00Z",
        "periodEnd": "2026-12-19T19:46:35.2913895Z"
      },
      "networkStats": {
        "bytesIn": 5192351,
        "bytesOut": 1761377,
        "packetsIn": 16895,
        "packetsOut": 12982,
        "activeConnections": 29
      }
    }
  }
]
```

`GET /api/mock/nightwatcher/normal?applianceId=appliance-b`

```json
[
  {
    "category": "normal",
    "applianceId": "appliance-b",
    "timestamp": "2026-12-19T19:46:35.2954593Z",
    "data": {
      "sessionStats": {
        "activeSessions": 12,
        "totalSessionsToday": 347,
        "averageSessionDurationSeconds": 417.6,
        "failedLoginAttempts": 5
      }
    }
  }
]
```

### Removing this mock

Delete `MochApi/Nightwatcher/` and `MochApi.Tests/`, revert the `Program.cs` changes (singleton registration, `"Nightwatcher"` CORS policy, `public partial class Program`), the `MochApi.slnx` entry and this README section. Nothing else in the app depends on it.
