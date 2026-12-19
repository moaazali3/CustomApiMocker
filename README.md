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

*   `AGENTS.md`: Agent/developer reference for the mocker and the hidden Nightwatcher mock. It is embedded into `MochApi.dll` and rendered as the hidden control page's **API Reference** section, so the page and this file stay in sync.
*   `Controllers/MockController.cs`: The core API logic handling `PUT` requests to create mocks and `GET` requests to retrieve them.
*   `Nightwatcher/`: Hidden Gateman stand-in for the Nightwatcher monitoring dashboard (see below).
    *   `NightwatcherController.cs`: The three hidden `GET` endpoints.
    *   `NightwatcherAuthController.cs`: Hidden mock `POST login` / `GET me` endpoints for Nightwatcher auth.
    *   `NightwatcherControlController.cs`: Hidden tester control page + control API.
    *   `ControlPage.html`: Single static page (vanilla JS) for the hidden control surface.
    *   `NightwatcherApiReference.cs`: Embeds `AGENTS.md` and renders it to HTML for the control page's API Reference.
    *   `GatemanMockService.cs`: In-memory generator registered as a DI singleton.
    *   `NightwatcherAuthService.cs`: In-memory test users and token store (mock auth only).
    *   `NightwatcherModels.cs`: Wire-contract DTOs and route constants.
    *   `NightwatcherAuthModels.cs`: Mock-auth request/response DTOs.
*   `wwwroot/`: Contains the frontend assets.
    *   `index.html`: The main user interface.
    *   `style.css`: Glassmorphism styling and dark mode theme.
    *   `app.js`: Frontend logic, JSON validation, and API interaction.
*   `MochApi.Tests/`: xUnit integration tests (`dotnet test` from the repo root).

## 🕵️ Hidden mock: Gateman feed for Nightwatcher (temporary)

> **Branch-only and temporary.** This lives on `feature/nightwatcher-mock` only and is meant to be removed once the real Gateman service exists. It is **not** referenced anywhere in the mocker UI (`wwwroot/` is unchanged) and is excluded from Swagger via `[ApiExplorerSettings(IgnoreApi = true)]`.

These endpoints simulate **Gateman**, an appliance monitoring service, so the separate **Nightwatcher** dashboard can develop against a stable contract before the real service exists. The three data endpoints are `GET`, return `application/json`, and **always return a JSON array of envelopes** (one per appliance; one element when filtered). A small mock auth API (below) lets the dashboard exercise login and the current-user call.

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
| `scenario` | `healthy`, `degraded`, `down` | One-request override that forces every (or the filtered) appliance into that state. See the scenario table. Unknown value → `400` with `{ "error": "..." }`. Wins over the persisted control-page override for that request only; does not persist into later requests. |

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

`scenario` is accepted by all three endpoints (it is validated everywhere), but it only changes the `critical` payload. Request overrides are applied for that request only and never modify an appliance's stored personality or any persisted override set from the hidden control page (see below).

### State, counters and timestamps

* Everything is **in-memory only** (no database, no persistence); all state resets when the app restarts, which is expected for this mock.
* Each appliance keeps its own counters, updated on every `medium` / `normal` poll that includes it:
  * `decisionStats.allowedCount`, `blockedCount`, `flaggedCount` and `sessionStats.totalSessionsToday` only ever increase, and reset at **00:00 UTC** (`decisionStats.periodStart` is that UTC midnight, `periodEnd` is the envelope timestamp).
  * `networkStats.bytesIn`, `bytesOut`, `packetsIn`, `packetsOut` only ever increase for the lifetime of the process (and return to 0 on **Reset all** or restart).
  * `activeConnections`, `activeSessions`, `failedLoginAttempts` and `averageSessionDurationSeconds` are gauges: they drift within personality ranges.
* `securityEvents` is a rolling buffer of the **20 most recent** events per appliance, newest first (`occurredAt` descending). Fewer than 20 are returned until enough events have occurred. Items are never dropped except by the 20-item cap.
* All timestamps are UTC ISO-8601 with a `Z` suffix. `services[].lastRestartAt` is fixed for the life of the process; `uptimeSeconds` increases in real time from a simulated boot time.
* Testers can persistently override personalities, single services, CPU/memory levels and inject security events from the hidden control page (below). Those overrides live in the same in-memory state and are cleared by its **Reset all** button.

### CORS

The Nightwatcher data and auth endpoints are decorated with `[EnableCors("Nightwatcher")]` (allow any origin, method and header) so Nightwatcher's frontend and backend can call them cross-origin during development. The existing mocker endpoints keep their original CORS behavior.

### Mock auth (test-only — not real security)

> ⚠️ **This is a mock login, not real security.** The test passwords are public in this README, passwords are compared as plain text, tokens are random opaque strings kept in memory (not signed JWTs), there is no rate limiting, refresh, revocation or logout, and all tokens are lost on restart. Never reuse this code or these credentials outside local/mock development.

Two fixed test users are built in:

| Username | Password | Role |
| --- | --- | --- |
| `admin` | `admin123` | `admin` |
| `viewer` | `viewer123` | `viewer` |

| Endpoint | Purpose |
| --- | --- |
| `POST /api/mock/nightwatcher/auth/login` | Body `{ "username": "...", "password": "..." }`. Correct credentials → `200` with `{ "token", "username", "role", "expiresAt" }`. Any wrong/missing/unknown credentials → `401` with `{ "error": "Invalid username or password." }`. |
| `GET /api/mock/nightwatcher/auth/me` | Send `Authorization: Bearer <token>`. Valid token → `200` with `{ "username", "role", "expiresAt" }`. Missing header, wrong scheme, unknown/expired token → `401` with `{ "error": "..." }`. |

* Tokens are valid for **8 hours** from login (`expiresAt` is UTC ISO-8601). Expired tokens are rejected by `/me`.
* Username matching is exact (case-sensitive).
* Like the rest of this mock, the auth endpoints are hidden from the mocker UI, excluded from Swagger via `[ApiExplorerSettings(IgnoreApi = true)]`, use the same `Nightwatcher` CORS policy, and reset completely when the app restarts.

```bash
# Login
curl -X POST http://localhost:5000/api/mock/nightwatcher/auth/login \
  -H "Content-Type: application/json" \
  -d '{ "username": "admin", "password": "admin123" }'
# → 200
# { "token": "<opaque token>", "username": "admin", "role": "admin", "expiresAt": "2026-12-20T06:00:00Z" }

# Current user
curl http://localhost:5000/api/mock/nightwatcher/auth/me \
  -H "Authorization: Bearer <opaque token>"
# → 200
# { "username": "admin", "role": "admin", "expiresAt": "2026-12-20T06:00:00Z" }
```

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

### Hidden tester control page (`/nw-control-9f3a7c`)

A single static HTML page (vanilla JS, no external assets) for driving the mock state while testing. It is **not linked** from the mocker UI, its scripts, or Swagger — the path is documented only here and in `AGENTS.md`. The page itself is unauthenticated and mock-only; its **API Reference** section renders `AGENTS.md` in full, followed by a **Try it** form for the mock auth endpoints. There is no real security anywhere in this mock.

- **Page:** `GET /nw-control-9f3a7c`
- **Control API:** everything lives under that same hidden base path.

Changes made here are **persistent** (not per-request): they apply to the next poll of the mock endpoints and stay until changed again or reset.

| Control | What it does |
| --- | --- |
| Appliance state | `Default` restores the appliance's built-in personality; `Healthy` / `Degraded` / `Down` pins that scenario for the appliance on every subsequent poll. |
| Services | `Force down` / `Force up` pins a single service; `Auto` clears the pin so it follows the appliance state again. |
| CPU / memory level | Pins CPU and/or memory to a chosen percentage (0–100); `Clear pins` returns both to automatic generation. Leaving one field blank keeps (or clears) only the other metric's pin. |
| Inject security event | Adds an event with the chosen severity (`low`, `medium`, `high`) to the appliance's rolling buffer; the next `medium` poll returns it, and it stays until pushed out by 20 newer events or reset. |
| Reset all | Restores every appliance to its startup defaults: built-in personality, initial metrics and counters, empty event buffer, and clears all scenario, service, CPU/memory and injected-event state. |

**Override precedence** (highest first): forced single-service override → `?scenario=` request parameter → persisted appliance scenario override → built-in personality. CPU/memory pins replace the generated values regardless of scenario. `?applianceId=` filtering works unchanged alongside overrides.

**Live JSON preview:** the page calls the real mock endpoint and pretty-prints the exact current response. Choose `critical` / `medium` / `normal` and all appliances or a single one; the full URL being previewed (`origin + /api/mock/nightwatcher/<category>[?applianceId=...]`) is shown above the JSON with its own **Copy URL** button. The preview auto-refreshes every 3 seconds while the tab is visible (can be toggled off), and also has **Refresh now** and **Copy JSON** buttons. Previewing counts as a real poll: `medium`/`normal` previews advance counters and `critical` previews move resource values, exactly as Nightwatcher's polling would.

**API Reference & auth try-it:** the same page has an **API Reference** section that renders the full `AGENTS.md` reference (backend-facing data endpoints, frontend-facing mock auth, query parameters, fields, scenario/counter behavior, example responses, test users, control-page usage and removal notes). `AGENTS.md` is embedded into the app at build time and rendered on each page request, so the in-page reference cannot drift from the repository document. Its **Try it** form fills a test user and calls the real auth endpoints from the browser, showing the HTTP status and JSON body for login and `/auth/me`; the token is kept only in page memory. See the mock auth warning above — it is not real security.

Control API reference (JSON in, JSON out; all paths below are prefixed with `/nw-control-9f3a7c`):

| Method & path | Body | Effect |
| --- | --- | --- |
| `GET /nw-control-9f3a7c` | — | The control page (`text/html`). |
| `GET /nw-control-9f3a7c/api/state` | — | Current state: `{ "appliances": [...], "generatedAt": "..." }`. |
| `POST /nw-control-9f3a7c/api/appliances/{applianceId}/scenario` | `{ "scenario": "healthy" \| "degraded" \| "down" \| "default" }` | Sets or clears the persisted scenario override. |
| `POST /nw-control-9f3a7c/api/appliances/{applianceId}/services/{serviceName}/override` | `{ "status": "down" \| "running" \| "default" }` | Forces a service down/up, or clears the override (`default`). |
| `POST /nw-control-9f3a7c/api/appliances/{applianceId}/resources` | `{ "cpuPercent": number \| null, "memoryPercent": number \| null }` | Pins CPU/memory (0–100); `null` clears that pin. |
| `POST /nw-control-9f3a7c/api/appliances/{applianceId}/events` | `{ "severity": "low" \| "medium" \| "high" }` | Injects a security event into the appliance's buffer. |
| `POST /nw-control-9f3a7c/api/reset` | `{}` | Resets every appliance to defaults. |

Mutation endpoints and `/api/state` return the updated snapshot (`appliances[]` + `generatedAt`); the event endpoint additionally returns `injectedEvent`. Errors match the mock endpoints: unknown appliance or service → `404 { "error": "..." }`, invalid scenario/status/severity/percentage → `400 { "error": "..." }`.

### Removing this mock

Delete `MochApi/Nightwatcher/` (including `ControlPage.html` and `NightwatcherApiReference.cs`) and `MochApi.Tests/`, revert the `Program.cs` changes (service registrations, `"Nightwatcher"` CORS policy, `public partial class Program`), remove the `ControlPage.html` content item and the `AGENTS.md` embedded-resource item from `MochApi.csproj`, remove the `MochApi.slnx` test entry and the Nightwatcher section from this README, and delete or trim `AGENTS.md`. Nothing else in the app depends on it.
