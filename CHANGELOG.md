# AI Status Monitor — Changelog

All notable changes to the project, version by version. Each entry maps to the matching `src\<version>\` snapshot and `release\<version>\AIStatusMonitor.exe` binary.

## [1.0.0] — 2026-05-12

**First public release.**

### Core

- Desktop console for AI provider status monitoring. C# / .NET 10 / WPF, single-file self-contained `.exe`, no installer, no telemetry, no AI API keys.
- 14 providers monitored out of the box: OpenAI, Anthropic Claude, Google Gemini / AI Studio, Google Vertex AI, Azure OpenAI, Azure AI Foundry, Mistral, Groq, Perplexity, Cohere, DeepSeek, xAI, Hugging Face, Replicate.
- 4 parser implementations to cover every endpoint shape: Atlassian Statuspage `summary.json`, Google Cloud `incidents.json`, Azure status RSS, xAI custom RSS feed.

### Status, SLA & history

- Six-class normalised `Status` enum: `Operational`, `Degraded`, `Partial Outage`, `Major Outage`, `Maintenance`, `Unknown`. Consistent across every provider regardless of upstream vocabulary.
- Historical incident import on first launch (Statuspage `/api/v2/incidents.json`, Google Cloud `incidents.json`, Azure RSS, xAI feed). Providers that returned zero incidents are NOT flagged as imported — they retry on the next launch.
- Live transition tracking: `StatusFetcher` opens/closes incident intervals as it observes state changes, so SLA reflects observations between polls too.
- **SLA computation: interval merging, not event-walking.** Overlapping incidents are merged before computing downtime so the same outage covered by two component-level incidents does not double-count.
- **Coverage check before publishing a number.** When the earliest recorded data point for a provider doesn't cover at least 80 % of the requested window, the SLA field returns `null` ("Insufficient history" in the UI / `null` in JSON) rather than a misleading 100 %.
- **SLA penalty applies to outages only.** Only `Partial Outage` + `Major Outage` deduct from the headline percentage. `Degraded` performance and `Maintenance` are tracked in the timeline but do not subtract from the SLA — matches industry SLA reporting convention.
- **Per-window trend arrows.** Each of 7-day / 30-day / 90-day windows is compared against the same-length window immediately before it; an arrow (`↑` improving, `↓` degrading, `→` stable within ±0.05 pp) and the delta in percentage points are rendered next to the number.

### UI

- Polished dashboard with hero "Overall AI Health" card, six tinted KPI cards (Operational / Degraded / Partial / Major / Maintenance / Unknown counts) and a premium provider row layout.
- Provider row exposes 7-day uptime as the primary stat (larger card with accent border + `DEFAULT` badge), 30-day and 90-day as secondaries.
- 90-day daily-bucket sparkline beneath each provider — gray cells before any recorded data, coloured cells for incident days. Matches the visual convention used by every Statuspage installation.
- Per-provider component drilldown — Statuspage providers report sub-components ("claude.ai", "Claude Code", "console.anthropic.com" …) which are surfaced inside a collapsible "Show details" section on each row.
- Sticky mode: frameless always-on-top widget pinned to the top-right of the primary display, showing the provider list with status dots. Drag-handle at the top, close button.
- System tray icon whose colour reflects the worst observed status across enabled providers.
- Two themes: a polished light palette and a NOC-style dark palette (toggle from the menu or via the ◐ toolbar button). Driven entirely by WPF design tokens in `Theme\Tokens.{Light,Dark}.xaml`.
- About dialog with version, 3389 logo, tagline, services teaser and clickable CTAs ("Visit 3389.ro", "Discuss a project").
- Top menu bar (File / View / Tools / Help) for discoverability — every action is also one click away from the toolbar.
- Title bar shows the running version: `AI Status Monitor — v1.0.0`.

### Localisation

- 8 UI languages with comprehensive coverage (~80 keys/language): **English, Română, Español, Português, Français, Deutsch, Italiano, 中文**.
- Language switches at runtime — the LocalizationManager re-emits PropertyChanged on its indexer so every XAML binding repaints instantly, and `MainViewModel` re-applies the snapshot so C#-set strings (trend labels, expand toggle, "Insufficient history", etc.) pick up the new language without a restart.
- The HTTP API and the embedded Swagger UI documentation stay in English (technical surface).

### HTTP API + Swagger

- Local HTTP server bound to `127.0.0.1:12100`. Exposes:
  - `/api/health` — liveness probe (public, no auth)
  - `/api/status` — current snapshot of every enabled provider
  - `/api/providers` — full catalogue + enabled set
  - `/api/providers/enabled` — bulk-set the enabled providers
  - `/api/config` (GET/POST) — full configuration document
  - `/api/refresh-now` — trigger an immediate poll
  - `/api/history` — recent status transitions
  - `/api/sla` and `/api/sla/{providerId}` — current + previous-period SLA per window with delta
  - `/api/incidents` and `/api/incidents/{providerId}` — raw incident intervals
  - `/api/components/{providerId}` — sub-component live status
  - `/api/diagnostics` — per-provider import / fetch diagnostic snapshot
  - `/docs` — Swagger UI (loads spec from `/api/openapi.json`)
- Bearer-token authentication. Token auto-generated on first run; visible in the API Configuration window with copy/regenerate.
- Rate limiting (default 60 req/min/IP, sliding window, returns `HTTP 429 + Retry-After`).
- IP whitelist / blacklist (the listener is already bound to `127.0.0.1`; the lists are for application-level enforcement on top of that).
- "Best practice" defaults: API running, token required, rate limit on.
- API can be started / stopped at runtime from the API Configuration window without restarting the application.

### Notifications & integration

- Windows toast notifications on every status transition (severity-coloured icon).
- Outbound webhook sender — fires a JSON POST to a user-configured URL on every transition. Payload format is Slack/Discord/Teams/Zapier compatible (`text` field + structured fields).
- "Start with Windows" toggle — writes the registry value under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`.
- System tray menu (Dashboard / Sticky widget / Refresh now / Settings / API Configuration / Quit).

### Privacy

- No API keys are accepted, stored, or used.
- No prompts, responses, tokens or AI traffic are ever read or stored.
- Only public, anonymous status endpoints are contacted.
- All configuration and history files live under `%APPDATA%\AIStatusMonitor\` on the local machine.

### Build & deployment

- .NET 10 SDK, single-file self-contained publish via `dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true`.
- Output: a 72 MB single `.exe` that bundles the .NET runtime and WPF native libraries — runs on any Windows 10/11 x64 machine, no runtime install needed.
- `build-release.bat` automates the published build.
- See `docs/BUILD.md` for the full toolchain setup.

### Provider notes (worth knowing)

- **Anthropic, OpenAI, Groq, Cohere, Replicate** — well-behaved Atlassian Statuspage. ~50 incidents/provider get back-filled at startup, ample 90-day SLA coverage.
- **DeepSeek** — the custom-domain `status.deepseek.com` is hosted in Beijing behind Alibaba's CDN and resets the TCP connection at TLS handshake for Windows SChannel clients (TLS-fingerprint anti-bot). We fetch the underlying Atlassian Statuspage endpoint at `deepseek.statuspage.io` instead — identical data, reachable from everywhere.
- **xAI** — custom RSS feed at `status.x.ai/feed.xml`. Categories only encode lifecycle (`active` / `resolved`), severity has to be inferred from the title text. Our parser pulls 90+ historical incidents.
- **Google Cloud Status** — `incidents.json` only ever exposes ~4 recent incidents (any `?count=` / `?days=` parameter returns the same set). The `Vertex Gemini API` product tag is matched for Google Gemini / AI Studio. SLA percentages are accurate but historical depth is constrained by Google.
- **Azure** — public RSS feed, filtered by service tag. Limited historical depth.
- **Mistral, Hugging Face** — both have migrated off Atlassian Statuspage to custom static pages without a public JSON / RSS endpoint. They are listed in the catalogue but show "Insufficient history" because we have no machine-readable source. Not a bug on our side.
