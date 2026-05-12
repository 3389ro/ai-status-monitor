# AI Status Monitor — HTTP API

The application embeds a local HTTP server bound to `http://127.0.0.1:12100`
(port configurable via Settings / API Configuration). It surfaces everything
the dashboard knows about, so scripts, dashboards and other tools can consume
the same data.

## Authentication

Bearer-token authentication is **on by default**. The token is auto-generated
on first run and shown in the **API Configuration** window (Help menu → API
configuration… or the `API` toolbar button). You can regenerate it at any
time.

Send it as:

```
Authorization: Bearer <token>
```

The following paths bypass authentication intentionally:
- `/api/health`
- `/docs` and `/docs/`
- `/api/openapi.json`

## Rate limiting & IP access control

- **Rate limit**: default 60 requests/minute per client IP, sliding window.
  Responses past the limit are `HTTP 429` with `Retry-After: 60`.
- **IP whitelist**: empty by default (allow all). When non-empty, only IPs
  on the list may reach any endpoint.
- **IP blacklist**: empty by default. IPs on the list receive `HTTP 403`.

The listener binds to `127.0.0.1` only — by default, only local processes
can reach the API. The white/blacklist lives on top of that for defence
in depth.

## Endpoints

| Method | Path | Auth | Description |
|---|---|---|---|
| `GET` | `/api/health` | public | Liveness probe (`{ ok: true, time }`) |
| `GET` | `/docs` | public | Swagger UI HTML page |
| `GET` | `/api/openapi.json` | public | OpenAPI 3.0.3 spec |
| `GET` | `/api/status` | bearer | Latest snapshot of every monitored provider |
| `GET` | `/api/providers` | bearer | Full provider catalogue with enabled flags |
| `POST` | `/api/providers/enabled` | bearer | Replace the enabled-provider set |
| `GET` | `/api/config` | bearer | Full configuration document |
| `POST` | `/api/config` | bearer | Replace the configuration document |
| `POST` | `/api/refresh-now` | bearer | Trigger an immediate refresh |
| `GET` | `/api/history` | bearer | Most-recent-first list of status transitions (audit log) |
| `GET` | `/api/sla` | bearer | SLA + trend for every monitored provider |
| `GET` | `/api/sla/{providerId}` | bearer | SLA + trend for a single provider |
| `GET` | `/api/incidents` | bearer | All recorded incident intervals (imported + live) |
| `GET` | `/api/incidents/{providerId}` | bearer | Incident intervals for a single provider |
| `GET` | `/api/components/{providerId}` | bearer | Live sub-component status from the provider's status page |
| `GET` | `/api/diagnostics` | bearer | Per-provider import + fetch diagnostic snapshot |

## SLA response shape

`GET /api/sla` returns:

```json
{
  "generated_at": "2026-05-12T10:00:00Z",
  "sla_excludes": ["Degraded", "Maintenance", "Unknown"],
  "providers": [
    {
      "provider_id": "anthropic",
      "provider_name": "Anthropic Claude",
      "current_status": "Operational",
      "windows": {
        "h24": 100.00,
        "d7":  98.50,
        "d30": 99.10,
        "d90": null
      },
      "trend": {
        "d7":  -1.50,
        "d30":  0.05,
        "d90":  null
      },
      "previous": {
        "d7":  100.00,
        "d30":  99.05,
        "d90":  null
      }
    }
  ]
}
```

- Window values are SLA % (0–100), rounded to 2 decimals.
- A `null` window means our recorded history covers less than 80 % of that
  lookback period — we deliberately refuse to publish a misleading 100 %.
- `trend.dX` is `windows.dX − previous.dX` in percentage points (positive =
  improving, negative = degrading). Null when either side is null.
- `sla_excludes` lists the severities that do **not** subtract from the SLA
  (matches industry convention — only `Partial Outage` + `Major Outage`
  count toward downtime).

## Useful curl recipes

```bash
TOKEN=$(cat "$APPDATA/AIStatusMonitor/config.json" | jq -r .api.token)

# Health
curl -s http://127.0.0.1:12100/api/health

# Full SLA table
curl -s -H "Authorization: Bearer $TOKEN" \
     http://127.0.0.1:12100/api/sla | jq

# Just OpenAI's 7-day uptime
curl -s -H "Authorization: Bearer $TOKEN" \
     http://127.0.0.1:12100/api/sla/openai | jq '.windows.d7'

# Trigger an immediate refresh
curl -s -X POST -H "Authorization: Bearer $TOKEN" \
     http://127.0.0.1:12100/api/refresh-now

# Diagnostic snapshot (which providers got history-imported)
curl -s -H "Authorization: Bearer $TOKEN" \
     http://127.0.0.1:12100/api/diagnostics | jq
```

## Configuration via API

`POST /api/config` accepts the full configuration document:

```json
{
  "port": 12100,
  "refresh_seconds": 60,
  "always_on_top": false,
  "sticky_mode": false,
  "sound_enabled": true,
  "toast_enabled": true,
  "start_with_windows": false,
  "webhook_url": "",
  "webhook_enabled": false,
  "language": "en",
  "enabled_providers": ["openai", "anthropic", "google_aistudio"],
  "api": {
    "enabled": true,
    "require_token": true,
    "token": "…",
    "rate_limit_enabled": true,
    "rate_limit_per_minute": 60,
    "ip_whitelist": [],
    "ip_blacklist": []
  }
}
```

The store applies validation (port range, refresh-interval clamping, unknown
provider IDs rejected) before persisting to `%APPDATA%\AIStatusMonitor\config.json`.

## Swagger UI

Open `http://127.0.0.1:12100/docs` in your browser. The HTML page loads
Swagger UI from a CDN and points it at `/api/openapi.json`. You can paste
your bearer token in the Authorize dialog and try every endpoint live.
