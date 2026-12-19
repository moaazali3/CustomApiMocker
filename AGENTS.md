# AGENTS.md — Custom API Mocker and Nightwatcher mock

This is the reference for AI agents and developers working in this repository. The hidden Nightwatcher control page renders this exact file as its **API Reference** section: `AGENTS.md` is embedded into `MochApi.dll` at build time and converted to HTML by `MochApi/Nightwatcher/NightwatcherApiReference.cs`, so the page and this document cannot drift apart. Whenever endpoints, fields, or behavior change, update this file and `README.md` in the same change and run the test suite.

## What this project is

- **Custom API Mocker:** a .NET 10 ASP.NET Core Web API with a vanilla HTML/CSS/JS frontend in `MochApi/wwwroot/`. Paste JSON and get a disposable mock endpoint. The existing mocker API is `PUT /api/mock` (create; returns `{ mockId, url, expires_in: "24 Hours" }`) and `GET /api/mock/{id}` (serve the payload with optional `?status=` and `?delay=`); payloads live in `IMemoryCache` for 24 hours.
- **Nightwatcher / Gateman mock:** a hidden, temporary mock of **Gateman**, an appliance-monitoring service, so the separate **Nightwatcher** dashboard and its backend can develop against a stable contract before the real Gateman exists. It lives in `MochApi/Nightwatcher/`, is not linked from the mocker UI, and is excluded from Swagger via `[ApiExplorerSettings(IgnoreApi = true)]`. All of its endpoints, tokens, counters, overrides, and events are mock-only, in-memory, and reset when the app restarts. There is no real security anywhere in this mock.

## Nightwatcher mock endpoints

The data and auth controllers are decorated with `[EnableCors("Nightwatcher")]` (allow any origin, method, and header) so Nightwatcher's frontend and backend can call them cross-origin during development. The existing mocker endpoints keep their original `AllowAll` CORS behavior. All JSON responses are `application/json`; all timestamps are UTC ISO-8601 with a `Z` suffix.

### Backend-facing: Gateman data feed

Nightwatcher's backend polls these `GET` endpoints. Every call is a real poll and mutates the in-memory state as described below.

| Endpoint | Category | Typical pull rate |
| --- | --- | --- |
| `GET /api/mock/nightwatcher/critical` | `critical` | fastest |
| `GET /api/mock/nightwatcher/medium` | `medium` | medium |
| `GET /api/mock/nightwatcher/normal` | `normal` | slowest |

Each endpoint always returns a JSON array of envelopes: three elements in the order `appliance-a`, `appliance-b`, `appliance-c`, or one element when filtered with `applianceId`.

#### Query parameters

| Parameter | Accepted values | Behavior |
| --- | --- | --- |
| `applianceId` | `appliance-a`, `appliance-b`, `appliance-c` (trimmed, case-insensitive) | Returns only that appliance's envelope. Omitted or whitespace returns all three. Unknown id returns `404` with `{ "error": "Appliance '<id>' not found." }`. |
| `scenario` | `healthy`, `degraded`, `down` (trimmed, case-insensitive) | One-request override that forces the appliance(s) into that scenario. Validated on all three endpoints, but only changes the `critical` payload. Wins over the persisted control-page scenario override for that request only and never persists. Unknown value returns `400` with `{ "error": "Unknown scenario '<value>'. Valid values: healthy, degraded, down." }`. |

Error precedence: `scenario` is validated before `applianceId` lookup, so an invalid scenario returns `400` even if the appliance id is also unknown.

#### Envelope shape

```json
{
  "category": "critical",
  "applianceId": "appliance-a",
  "timestamp": "2026-12-19T19:46:35.1605027Z",
  "data": {}
}
```

Envelope fields: `category` (`critical`, `medium`, or `normal`), `applianceId`, `timestamp` (UTC), and `data` (category-specific, below).

#### critical data fields

`data` has exactly `appliance`, `resources`, and `services`.

| Object | Fields |
| --- | --- |
| `data.appliance` | `applianceId`, `name`, `model`, `serialNumber`, `firmwareVersion`, `location`, `status` (`online` or `offline`), `lastSeenAt` (UTC) |
| `data.resources` | `cpuPercent`, `memoryPercent`, `diskPercent`, `temperatureCelsius`, `uptimeSeconds` |
| `data.services[]` | `name`, `status` (`running`, `degraded`, or `down`), `version`, `lastRestartAt` (UTC) |

Every appliance has the same three services, in this order: `gateway-agent`, `telemetry-relay`, `policy-engine`.

| Appliance | Name | Model | Serial | Firmware | Location | Service versions (gateway-agent / telemetry-relay / policy-engine) |
| --- | --- | --- | --- | --- | --- | --- |
| `appliance-a` | North Wing Gateway | Gateman Edge GX-100 | GM-AX100-0001 | 4.2.1 | Building A - Server Room 1 | 2.4.1 / 1.8.0 / 3.1.2 |
| `appliance-b` | East Wing Controller | Gateman Edge GX-200 | GM-BX200-0002 | 4.1.7 | Building B - Floor 2 IDF | 2.4.1 / 1.7.3 / 3.1.2 |
| `appliance-c` | South Wing Core | Gateman Core GC-500 | GM-CX500-0003 | 4.0.9 | Building C - Data Hall | 2.3.9 / 1.7.1 / 3.0.8 |

All appliances are `online` by default. Each appliance has a fixed personality; values jitter on every `critical` poll inside its ranges and never switch personality on their own.

| Appliance | Default personality | CPU % | Memory % | Disk % | Temp °C | Default services | Default security-event behavior (per `medium` poll) |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `appliance-a` | `healthy` | 20–55 | 38–62 | 40–55 | 38–52 | all `running` | 15% chance of one `low` event |
| `appliance-b` | `degraded` | 60–85, with 15% chance per poll of a spike to 90–98.5 | 66–84 | 62–74 | 55–68 | `telemetry-relay` `degraded`, other two `running` | 60% chance of one event (`low` 25%, `medium` 75%) |
| `appliance-c` | `critical` | 74–92 | 86–97 | 88–95 | 66–80 | `policy-engine` `down`, other two `running` | 95% chance of 1–3 events (`medium` 25%, `high` 75%) |

`critical` timing fields:

- `lastSeenAt` is `timestamp` minus 1–9 seconds when `online`, or minus 8–24 minutes when `offline` (`scenario=down` or a persisted `down` override).
- `uptimeSeconds` starts from a simulated boot and increases in real time: 12 days 5 hours for `appliance-a`, 4 days 3 hours for `appliance-b`, 9 days 14 hours for `appliance-c`.
- `lastRestartAt` is fixed for the life of the process and is simulated as time before startup: `appliance-a` services 3 days, 9 days 2 hours, 1 day 4 hours; `appliance-b` 2 days, 6 days, 12 hours; `appliance-c` 21 days, 8 days, 14 days.

#### scenario overrides

`scenario` changes only the `critical` payload (including when filtering with `applianceId`) for that single request. `medium` and `normal` accept and validate the parameter but ignore its effect.

| Scenario | `appliance.status` | Service statuses (every appliance) | `critical` resources CPU / memory / disk / temp |
| --- | --- | --- | --- |
| `healthy` | `online` | all `running` | 20–55 / 35–60 / 40–60 / 36–52 |
| `degraded` | `online` | second service (`telemetry-relay`) `degraded`, other two `running` | 60–85 / 66–84 / 60–75 / 55–68 |
| `down` | `offline` | all `down` | 85–98 / 88–97 / 88–96 / 70–82 |

Override precedence, highest first: forced single-service override from the control page, `?scenario=` request parameter, persisted appliance scenario override from the control page, built-in personality. Tester CPU/memory pins replace the generated values for that appliance regardless of scenario. A `?scenario=` request override never persists and never modifies the stored personality or a control-page override.

#### medium data fields

`data` has exactly `securityEvents`, `decisionStats`, and `networkStats`. `medium` polls advance counters and may append security events for every appliance included in the response.

| Object | Fields |
| --- | --- |
| `data.securityEvents[]` | `eventId`, `type`, `severity` (`low`, `medium`, or `high`), `message`, `sourceIp`, `occurredAt` (UTC) |
| `data.decisionStats` | `allowedCount`, `blockedCount`, `flaggedCount`, `periodStart` (UTC), `periodEnd` (UTC) |
| `data.networkStats` | `bytesIn`, `bytesOut`, `packetsIn`, `packetsOut`, `activeConnections` |

Counter behavior per `medium` poll:

- `allowedCount += 5..40`, `blockedCount += 0..4`, `flaggedCount += 0..3`.
- `bytesIn += 40,000..599,999`, `bytesOut += 15,000..259,999`, `packetsIn += 300..1,799`, `packetsOut += 200..1,399`.
- `activeConnections` is a gauge that random-walks within the appliance's connection range (step up to 3): `appliance-a` 3–18, `appliance-b` 15–55, `appliance-c` 40–110.
- `decisionStats.periodStart` is the current UTC midnight and `periodEnd` equals the envelope `timestamp`. At a UTC date change the three decision counters reset to 0 before being incremented.
- `securityEvents` is a rolling buffer of at most **20** events per appliance, newest first (`occurredAt` descending). Event ids are unique GUID hex strings without dashes; `sourceIp` is a random IPv4 address. Generated event templates: low = `login_success`, `config_read`, `session_refresh`; medium = `failed_login`, `config_change`, `rate_limit_exceeded`; high = `brute_force_detected`, `unauthorized_access_attempt`, `malware_signature_match`.
- Injected events from the control page are inserted at the head of the buffer with a timestamp at least 1 ms after the previous newest event; they stay until pushed out by the 20-event cap or a reset.

#### normal data fields

`data` has exactly `sessionStats`.

| Object | Fields |
| --- | --- |
| `data.sessionStats` | `activeSessions`, `totalSessionsToday`, `averageSessionDurationSeconds`, `failedLoginAttempts` |

Counter behavior per `normal` poll:

- `activeSessions` is a random-walk gauge inside the appliance's range (step up to 2): `appliance-a` 2–8, `appliance-b` 6–20, `appliance-c` 10–35.
- `totalSessionsToday += 1..6`; it is day-scoped and resets to 0 at a UTC date change before incrementing. Startup values are `appliance-a` 124, `appliance-b` 341, `appliance-c` 518.
- `averageSessionDurationSeconds` is a random-walk gauge inside 120–900 (step up to 30); it starts at 420.
- `failedLoginAttempts` is a random-walk gauge inside the appliance's range (step up to 1): `appliance-a` 0–2, `appliance-b` 0–6, `appliance-c` 3–15.

#### State, counters, and timestamps

- All Nightwatcher mock state is in-memory only; there is no database. Everything resets when the app process restarts. The control page's **Reset all** also restores every appliance to its startup defaults (built-in personality, initial metrics, counters, empty security-event buffer, and no overrides).
- Data endpoint counters and event buffers advance only when that endpoint includes the appliance in a poll. `critical` advances resource jitter, `medium` advances decision/network/events, and `normal` advances session stats.
- `securityEvents`, `totalSessionsToday`, and `decisionStats` counters are scoped to the UTC day; network totals and the other gauges persist for the process lifetime (or until **Reset all**).
- All timestamps are UTC ISO-8601 with `Z`.

#### Error responses

| Condition | Status | Body |
| --- | --- | --- |
| Unknown `scenario` (all three data endpoints) | `400` | `{ "error": "Unknown scenario '<value>'. Valid values: healthy, degraded, down." }` |
| Unknown `applianceId` (all three data endpoints) | `404` | `{ "error": "Appliance '<id>' not found." }` |

### Frontend-facing: mock auth

> **Mock only — not real security.** Passwords are public test fixtures, compared as plain text, and tokens are random opaque strings kept in memory (not signed JWTs). There is no rate limiting, refresh, revocation, or logout. Never reuse this code or these credentials outside local/mock development.

Test users (fixed, exact case-sensitive username and password):

| Username | Password | Role |
| --- | --- | --- |
| `admin` | `admin123` | `admin` |
| `viewer` | `viewer123` | `viewer` |

| Endpoint | Request | Response |
| --- | --- | --- |
| `POST /api/mock/nightwatcher/auth/login` | JSON body `{ "username": "...", "password": "..." }` | `200` with `{ token, username, role, expiresAt }`; any wrong, missing, or unknown credentials → `401` with `{ "error": "Invalid username or password." }` |
| `GET /api/mock/nightwatcher/auth/me` | Header `Authorization: Bearer <token>` | `200` with `{ username, role, expiresAt }`; missing header, wrong scheme, empty token, or unknown/expired token → `401` with `{ "error": "..." }` |

Token and validation behavior:

- Username is trimmed and matched case-sensitively; password is matched exactly (empty password rejected).
- Every successful login creates a new token: 32 cryptographically random bytes encoded as unpadded base64url (43 characters). `expiresAt` is exactly 8 hours after login in UTC.
- Tokens are stored in an in-memory `ConcurrentDictionary`; expired tokens are rejected at `expiresAt` (`<=` now) and removed. All tokens are lost when the app restarts.
- `/auth/me` matches the `Bearer ` prefix case-insensitively and passes the remainder to token validation. Error messages are:
  - missing/blank `Authorization` header → `"Missing Authorization header. Use: Authorization: Bearer <token>."`
  - non-`Bearer` scheme → `"Invalid Authorization header. Use: Authorization: Bearer <token>."`
  - `Bearer` with an empty token → `"Missing bearer token."`
  - unknown or expired token → `"Invalid or expired token."`
- Both auth routes are hidden from the mocker UI and Swagger, like the data routes.

`POST /api/mock/nightwatcher/auth/login` example:

```bash
curl -X POST http://localhost:5000/api/mock/nightwatcher/auth/login \
  -H "Content-Type: application/json" \
  -d '{ "username": "admin", "password": "admin123" }'
```

```json
{
  "token": "bXlveGFtcGxlLXRva2VuLWZvci10aGUtbW9jay1hdXRo",
  "username": "admin",
  "role": "admin",
  "expiresAt": "2026-12-20T06:00:00Z"
}
```

`GET /api/mock/nightwatcher/auth/me` with `Authorization: Bearer <token>` returns:

```json
{
  "username": "admin",
  "role": "admin",
  "expiresAt": "2026-12-20T06:00:00Z"
}
```

### Example responses

`GET /api/mock/nightwatcher/critical?applianceId=appliance-b`:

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

`GET /api/mock/nightwatcher/medium?applianceId=appliance-b` (up to 20 events may be returned; three shown):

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

`GET /api/mock/nightwatcher/normal?applianceId=appliance-b`:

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

### Hidden tester control page

A single static HTML page (vanilla JS, no external assets) for driving the mock state while testing. It is **not linked** from the mocker UI, its scripts, or Swagger; the path is documented only in `AGENTS.md` and `README.md`. The page itself is unauthenticated and mock-only; there is no real security anywhere in this mock.

- Page: `GET /nw-control-9f3a7c` (served by `NightwatcherControlController` with `Cache-Control: no-store`; base path constant `NightwatcherControlRoutes.Base`).
- Control API: everything lives under the same hidden base `/nw-control-9f3a7c`.
- **API Reference** section: renders this `AGENTS.md` file in the page (embedded at build, HTML-rendered on each request), followed by the interactive auth try-it form. Keeping `AGENTS.md` current automatically keeps the in-page reference current.

What the page controls (changes are **persistent** until changed again or reset, and apply to the next poll of the mock endpoints):

| UI control | Effect |
| --- | --- |
| Appliance state | `Default` clears the appliance's scenario override; `Healthy`, `Degraded`, `Down` pins that scenario for every subsequent poll of that appliance. |
| Services | `Force down` pins one service to `down`; `Force up` pins it to `running`; `Auto` clears the pin so it follows the appliance personality/scenario again. Service overrides are the highest-precedence override. |
| CPU / memory level | Pins CPU and/or memory to a chosen percentage (0–100); blank fields are sent as `null` and clear that pin; `Clear pins` clears both. Pins replace generated CPU/memory regardless of scenario. |
| Inject security event | Adds an event of the chosen severity (`low`, `medium`, `high`) at the head of the appliance's rolling buffer. The next `medium` poll returns it first; it remains until pushed out by 20 newer events or reset. |
| Reset all | Calls `POST /nw-control-9f3a7c/api/reset` and restores every appliance to startup defaults: personality, initial metrics, counters, empty event buffer, and no scenario/service/CPU/memory overrides. |
| Live JSON preview | Calls the real mock endpoint and pretty-prints the exact current response. Choose `critical`, `medium`, or `normal` and all appliances or one appliance; shows the full URL (`origin + /api/mock/nightwatcher/<category>[?applianceId=...]`) with **Copy URL**, pretty-printed JSON with **Copy JSON**, **Refresh now**, and auto-refresh every 3 seconds while the tab is visible (toggleable). Previewing counts as a real poll: `critical` moves resources, `medium`/`normal` advance counters/events. |
| API Reference and auth try-it | Shows this reference plus a **Try it** form (`Use admin`, `Use viewer`, username/password fields, `Login`, `Call /auth/me`, `Clear token`) that calls the real mock auth endpoints from the browser and shows HTTP status and JSON responses. The token is kept only in page memory. |

Control API (JSON in, JSON out; every path is prefixed with `/nw-control-9f3a7c`):

| Method and path | Request body | Effect and response |
| --- | --- | --- |
| `GET /nw-control-9f3a7c` | — | The control page (`text/html`). |
| `GET /nw-control-9f3a7c/api/state` | — | Current snapshot: `{ "appliances": [...], "generatedAt": UTC }`. |
| `POST /nw-control-9f3a7c/api/appliances/{applianceId}/scenario` | `{ "scenario": "healthy" }`, `"degraded"`, `"down"`, or `"default"` (also null/empty to clear) | Sets or clears the persisted scenario override; returns snapshot. Invalid value → `400`, unknown appliance → `404`. |
| `POST /nw-control-9f3a7c/api/appliances/{applianceId}/services/{serviceName}/override` | `{ "status": "down" }`, `"running"`, or `"default"` (aliases: `"up"` = `"running"`, `"auto"` = `"default"`; null/empty clears) | Forces a service down/up or clears its override; returns snapshot. Service name is matched case-insensitively. Invalid value → `400`, unknown appliance or service → `404`. |
| `POST /nw-control-9f3a7c/api/appliances/{applianceId}/resources` | `{ "cpuPercent": number or null, "memoryPercent": number or null }` | Pins CPU/memory (each null or 0–100, finite, rounded to 1 decimal); omitted or null clears that pin. Returns snapshot. Invalid value → `400`, unknown appliance → `404`. |
| `POST /nw-control-9f3a7c/api/appliances/{applianceId}/events` | `{ "severity": "low" }`, `"medium"`, or `"high"` | Injects a security event at the head of the buffer. Returns `{ injectedEvent, appliances, generatedAt }`. Invalid severity → `400`, unknown appliance → `404`. |
| `POST /nw-control-9f3a7c/api/reset` | `{}` | Resets every appliance to startup defaults; returns snapshot. |

Snapshot `appliances[]` fields (`ApplianceControlState`): `applianceId`, `name`, `defaultPersonality` (`healthy`, `degraded`, or `critical`), `scenarioOverride` (`null`, `healthy`, `degraded`, or `down`), `effectiveState` (the override name or `defaultPersonality`), `services[]` (each with `name`, `version`, `defaultStatus`, `effectiveStatus`, `overrideStatus`), `cpuOverride`, `memoryOverride` (both nullable numbers), `currentCpu`, `currentMemory` (override if pinned, otherwise the current generated value), and `securityEventCount` (0–20).

## Rules for working in this repository

- **Branch:** do all Nightwatcher work on `feature/nightwatcher-mock`; never commit Nightwatcher changes to `main`.
- **Do not break the existing mocker:** keep the existing `api/mock` endpoints, `wwwroot/` UI, and their tests working. Do not link or mention Nightwatcher routes or `nw-control` in the mocker UI assets or Swagger.
- **Keep new endpoints hidden:** new Nightwatcher controllers/actions must use `[ApiExplorerSettings(IgnoreApi = true)]`, stay unlinked from the mocker UI, and use the `Nightwatcher` CORS policy for data/auth endpoints. Keep this `AGENTS.md` and `README.md` in sync in the same change.
- **Run the full test suite before finishing:** `dotnet test MochApi.slnx` from the repository root; all tests must pass (Nightwatcher contract, behavior, auth, control-page tests and existing mocker regression tests).
- **In-memory by design:** counters, events, overrides, and tokens reset on app restart; do not add persistence or treat mock auth as real security.
- **Control page stays self-contained:** a single static HTML page with inline CSS/JS and no external assets/scripts/stylesheets. The full reference content comes from `AGENTS.md` via the embedded-resource renderer, not duplicate hand-maintained HTML.
- **Exact contract tests:** the Nightwatcher contract/control tests assert exact JSON property sets. Adding or renaming a field requires updating those tests and the docs in the same change.

## How to extend

Where the Nightwatcher mock lives:

- `MochApi/Nightwatcher/GatemanMockService.cs`: in-memory generator/state, personalities, counters, overrides, reset. Registered as a DI singleton.
- `MochApi/Nightwatcher/NightwatcherController.cs`: backend-facing `critical` / `medium` / `normal` routes and query validation.
- `MochApi/Nightwatcher/NightwatcherAuthService.cs`, `NightwatcherAuthController.cs`, `NightwatcherAuthModels.cs`: mock users, token store, and frontend-facing auth routes.
- `MochApi/Nightwatcher/NightwatcherControlController.cs`, `ControlPage.html`: hidden control surface (page plus control API).
- `MochApi/Nightwatcher/NightwatcherModels.cs`: wire DTOs, enums, and `NightwatcherControlRoutes`.
- `MochApi/Nightwatcher/NightwatcherApiReference.cs`: embeds `AGENTS.md` and renders it to HTML for the control page.
- `MochApi/Program.cs`: DI registrations (`GatemanMockService`, `TimeProvider.System`, `NightwatcherAuthService`) and the `Nightwatcher` CORS policy.
- `MochApi/MochApi.csproj`: content item for `Nightwatcher/ControlPage.html` and embedded-resource item for `../AGENTS.md` (logical name `MochApi.Agents.md`).
- `MochApi.Tests/Nightwatcher*Tests.cs`: contract, behavior, auth, and control tests. `MochApi.Tests/ExistingMockerTests.cs` covers the original mocker.

To add or change an endpoint:

1. Extend the appropriate service/controller under `MochApi/Nightwatcher/`. Use the hidden route prefixes (`api/mock/nightwatcher/...` or `nw-control-9f3a7c/api/...`), add `[EnableCors("Nightwatcher")]` for cross-origin data/auth endpoints, and `[ApiExplorerSettings(IgnoreApi = true)]`. Keep state in memory and thread-safe where shared.
2. If the endpoint is controllable from the hidden page, add the control action + UI and a control test; keep the page hidden and unauthenticated.
3. Update the endpoint tables, examples, and behavior notes in this `AGENTS.md` and in `README.md` in the same change. The control page's API Reference updates automatically from `AGENTS.md`; no duplicate HTML edit is needed.
4. Add/adjust tests and run `dotnet test MochApi.slnx`.

To add or change a response field:

1. Update the record in `NightwatcherModels.cs` (and the control-state record if the tester should see/override it), populate it in `GatemanMockService.cs` (and/or auth service), and update any control API/UI wiring if it is tester-adjustable.
2. Update the exact-property assertions in `MochApi.Tests/NightwatcherContractTests.cs` / `NightwatcherControlTests.cs` and add behavior coverage for the new field; update the response examples and field tables in `AGENTS.md` and `README.md` in the same change.
3. Run `dotnet test MochApi.slnx` and verify the hidden control page still renders the updated reference.

## Removing the Nightwatcher mock

When the real Gateman service exists, remove the mock completely:

- Delete `MochApi/Nightwatcher/` (all controllers, services, models, `NightwatcherApiReference.cs`, and `ControlPage.html`).
- Delete the Nightwatcher test files (`MochApi.Tests/NightwatcherContractTests.cs`, `NightwatcherBehaviorTests.cs`, `NightwatcherAuthTests.cs`, `NightwatcherControlTests.cs`) and, if the test project is no longer needed, remove `MochApi.Tests/` and its entry in `MochApi.slnx`.
- Revert the Nightwatcher changes in `MochApi/Program.cs`: remove the `MochApi.Nightwatcher` using, the `GatemanMockService`, `TimeProvider.System`, and `NightwatcherAuthService` registrations, the `"Nightwatcher"` CORS policy (keep `"AllowAll"`), and `public partial class Program` if no tests need it.
- Remove the `ControlPage.html` content item and the `../AGENTS.md` embedded-resource item from `MochApi/MochApi.csproj`.
- Remove the Nightwatcher section and related project-structure/removal notes from `README.md`, and delete or trim this `AGENTS.md`. Ensure `wwwroot/` and the existing mocker endpoints remain unchanged.
