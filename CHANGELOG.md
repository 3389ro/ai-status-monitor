# AI Status Monitor — Changelog

All notable changes to the project, version by version. Each entry maps to the matching `src\<version>\` snapshot and `release\<version>\AIStatusMonitor.exe` binary.

## [1.0.3] — 2026-05-14

**Theme: recovering history for Statuspage providers with an empty incident archive.**

MiniMax kept showing "Insufficient history" on every SLA window even though its status page clearly displays 90 days of per-component uptime bars. The cause: MiniMax's `incidents.json` archive is genuinely empty — it has never logged a formal incident — so the history importer had nothing to back-fill. But the page *does* publish history, as the per-day "uptime showcase" bars rendered into the page HTML.

### Added — uptime-showcase fallback for the Statuspage importer

- When a Statuspage provider's `incidents.json` returns **zero** qualifying incidents, `HistoryImporter.ImportUptimeShowcaseAsync` now scrapes the per-day uptime bars from the status page HTML:
  - Each `<rect class="uptime-day component-X day-N">` is one calendar day; the `fill` colour sits on the page's green→yellow→red uptime gradient.
  - The exact green / red / no-data hex values are read from the page's own `history.json` config — the colours are themeable per page, so nothing is hard-coded.
  - The relative `day-N` index is resolved to an absolute UTC date, so the synthesised `IncidentId` is stable across re-imports.
  - Each off-green day becomes a nominal one-hour interval (the bars carry no duration). Red-half days → Partial Outage (counts toward the SLA); green-yellow-half days → Degraded (shown on the 90-day timeline, excluded from the headline SLA, matching the "outages only" rule). An Operational coverage marker is recorded at the earliest monitored day so the windows are anchored.
- Net effect for MiniMax: 7-day and 30-day SLA now compute from real data (~97–98 %) instead of "Insufficient history". The 90-day window honestly stays "Insufficient history" — MiniMax's page only goes back ~44 days, less than the 80 % coverage the 90-day window requires.
- Providers with a healthy `incidents.json` (OpenAI, Anthropic, …) are **completely unaffected** — the fallback only runs when the incident archive is empty, so each status page is handled by whichever path fits its actual data.

### Notes

- No change to the live parser, the provider catalogue, the privacy stance, the HTTP API surface or any persisted format.
- The uptime-showcase SLA is an approximation — Statuspage's bars publish a per-day colour but no per-day duration. It is intentionally conservative and never a misleading 100 %.

## [1.0.2] — 2026-05-14

**Theme: recovering the providers that had gone dark.**

Three catalogued providers had migrated off Atlassian Statuspage and were showing "Unknown" / "Insufficient history" because their old `/api/v2/summary.json` URLs now return an HTML page (the Statuspage parser threw `invalid statuspage payload: '<' is an invalid start of a value`). Two of them publish perfectly good machine-readable feeds on their new platforms — they just needed a parser. The other two genuinely have no public endpoint and are now handled honestly.

### Added — two new parser families

- **`Instatus` parser** — Perplexity moved to Instatus. Reads `summary.json` for the live page state plus any active incidents / maintenances. Instatus exposes no public incident-history endpoint (`/v2/incidents.json`, `/history.json` and the RSS/Atom feeds all 404), so Perplexity's SLA is built from live observation only — honest, and a clear improvement over the previous state where the live fetch returned an 82-byte stub the old Statuspage parser mapped to "Operational" only by accident.
- **`BetterStack` parser** — Hugging Face moved to Better Stack. A single `index.json` carries *both* the live state (`aggregate_state` + a per-resource component list) *and* ~90 days of per-resource daily uptime history, so it feeds both the live parser and `HistoryImporter` from one endpoint. Hugging Face now reports real status, real sub-components and a real 90-day SLA. The importer also records an Operational-severity coverage marker at the start of the `status_history` span so a fully-healthy Better Stack provider anchors its SLA window correctly instead of falling back to "Insufficient history".

### Added — `Unsupported` parser kind for providers with no feed

- **Mistral AI** and **Zhipu AI (GLM)** publish JavaScript single-page apps (Mistral on Checkly, Zhipu a custom Vue app) with no stable public JSON/RSS endpoint. Mistral's only data path is a multi-step internal POST API behind an undocumented Nuxt server route; Zhipu's JS bundles are not served to non-browser clients at all. Both are now `ParserKind.Unsupported`: `StatusFetcher` short-circuits the fetch entirely — no pointless HTTP call, and no misleading "first seen" timestamp that would later let the SLA logic publish a number with no data behind it — and reports them as "Unknown — provider publishes no machine-readable status endpoint" instead of a raw JSON parse error.

### Changed

- **Perplexity** — `FetchUrl` → `https://status.perplexity.com/summary.json`, parser → `Instatus`.
- **Hugging Face** — `FetchUrl` → `https://status.huggingface.co/index.json`, parser → `BetterStack`.
- **Mistral AI** / **Zhipu AI (GLM)** — parser → `Unsupported`.
- `ParserKind` now has 7 values: `Statuspage`, `GoogleCloud`, `Azure`, `XaiRss`, `Instatus`, `BetterStack`, `Unsupported`. `ParserFactory` and `HistoryImporter.ImportProviderAsync` wired accordingly.
- OpenAPI spec `version` field bumped to `1.0.2` (it had been left at `1.0.0`).

### Notes

- 16 of the 18 catalogued providers now resolve to a working machine-readable source (up from 14 — Perplexity's old one only worked by accident); Mistral and Zhipu are honestly flagged as unsupported until they publish a real feed.
- No change to the privacy stance, the HTTP API surface, the SLA arithmetic, or any persisted format. `Status.Label()` values and the `incidents.json` / `config.json` shapes are untouched — existing state files load unchanged.

### Researched but not adopted

- **Mistral / Checkly** — `status.mistral.ai` is a Checkly-hosted Nuxt SPA. Its data path is `POST /api/status-page-resolver` (empty body resolves via the `Host` header) → returns only page *metadata* (id, name, theme); the actual status/component/incident data is fetched by a separate route that lives in one of dozens of lazy-loaded Nuxt chunks and was not worth reverse-engineering for a fragile, undocumented internal API. Left as `Unsupported`; revisit if Checkly ships a documented public feed.

## [1.0.1] — 2026-05-12

**Theme: Chinese AI providers.**

- **Added Moonshot AI (Kimi)** — `status.moonshot.cn`, standard Atlassian Statuspage. 16 sub-components, ~50-incident archive — the best historical coverage of the new batch.
- **Added MiniMax** — `status.minimax.io`, standard Atlassian Statuspage. 4 sub-components.
- **Added SiliconFlow** — `siliconflow.statuspage.io` (the custom domain `status.siliconflow.cn` doesn't resolve cleanly from outside CN; the underlying Atlassian endpoint does). 6 sub-components: www / api / cloud / webpage / docs / API.
- **Added Zhipu AI (GLM)** — `status.bigmodel.cn`. Zhipu publishes a Vue.js single-page-app status page with **no machine-readable JSON endpoint** (same situation as Mistral and Hugging Face). It's listed in the catalogue for completeness; the app reports it honestly as "Unknown" / "Insufficient history" rather than fabricating data. If Zhipu later publishes a real feed, only `ProviderRegistry.cs` needs a one-line `FetchUrl` change.
- Provider catalogue is now **18 providers**: OpenAI, Anthropic Claude, Google Gemini / AI Studio, Google Vertex AI, Azure OpenAI, Azure AI Foundry, Mistral, Groq, Perplexity, Cohere, DeepSeek, xAI, Hugging Face, Replicate, Moonshot AI (Kimi), MiniMax, SiliconFlow, Zhipu AI (GLM).
- All four new providers use the existing `Statuspage` parser + `HistoryImporter` path — no new parser code needed. Moonshot, MiniMax and SiliconFlow back-fill incident history on first launch exactly like the other Statuspage providers.
- Defaults unchanged — the new providers are opt-in from Settings, like every other non-default provider.
- `NOTICE.txt` updated with the new providers and a note on which catalogued providers do not expose a machine-readable feed.

### Researched but not added

- **Qwen / Alibaba, Baidu ERNIE, 01.AI / Yi, StepFun, Baichuan** — no reachable Atlassian-style or RSS status endpoint found from outside China at build time. Can be added later if/when they publish a machine-readable feed.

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
