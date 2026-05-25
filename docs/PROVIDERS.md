# AI Status Monitor — Provider notes

Per-provider notes and known issues. Read this before touching `Services\ProviderRegistry.cs` or the parsers — every entry in the catalogue has a different shape and most of them have quirks.

## Parser families

| Parser | Used by | Source format |
|---|---|---|
| `Statuspage` | OpenAI · Anthropic · DeepSeek · Groq · Cohere · Replicate · Moonshot AI / Kimi · MiniMax · SiliconFlow | Atlassian `summary.json` (current state + components + incidents) + `/api/v2/incidents.json` (archive). When `incidents.json` is empty, the importer falls back to scraping the per-day "uptime showcase" bars from the page HTML — see below. |
| `GoogleCloud` | Google AI Studio / Gemini · Vertex AI | `https://status.cloud.google.com/incidents.json` filtered by `ServiceTag` |
| `Azure` | Azure OpenAI · Azure AI Foundry | `https://azurestatuscdn.azureedge.net/en-us/status/feed/` (RSS) filtered by `ServiceTag` |
| `XaiRss` | xAI | `https://status.x.ai/feed.xml` (RSS, all resolved) |
| `Instatus` | Perplexity | `summary.json` (live page state + active incidents). No public history endpoint — SLA from live observation only |
| `BetterStack` | Hugging Face | `index.json` (live `aggregate_state` + per-resource components + ~90 days of embedded daily uptime history) |
| `Unsupported` | Mistral AI · Zhipu AI / GLM | No machine-readable feed — fetch is short-circuited, provider reported as "Unknown" |

## OpenAI

- Endpoint: `https://status.openai.com/api/v2/summary.json`
- ~50 historical incidents back-filled, ~25 components reported
- Healthy provider; no special handling needed

## Anthropic Claude

- Endpoint: `https://status.claude.com/api/v2/summary.json`
- ~50 historical incidents (typically 30–40 days of history given their incident frequency)
- 6 sub-components: claude.ai, console.anthropic.com, Claude API, Claude Code, Claude Cowork, Claude for Government — surfaced inside the row's "Show details" expander

## Google Gemini / AI Studio + Google Vertex AI

- Endpoint: `https://status.cloud.google.com/incidents.json`
- **Major limitation: Google publishes only ~4 incidents total in this feed**, regardless of query parameters (`?count=200`, `?days=365` — same response). Don't bother trying paging tricks; verified empirically.
- `ServiceTag` for AI Studio set to **`Gemini`** to match the product name "Vertex Gemini API" in the affected-products list. (We initially tried `AI Studio` which matched nothing.)
- Google does not list an "AI Studio" product specifically; the AI Studio UI sits on top of the Gemini API, so any Gemini API outage in `incidents.json` is what surfaces here.
- For Vertex AI, `ServiceTag` is `Vertex AI`.
- The 90-day SLA legitimately shows `100 %` most of the time — Google is genuinely stable + their feed is sparse. Not a bug.

## Azure OpenAI / Azure AI Foundry

- Endpoint: `https://azurestatuscdn.azureedge.net/en-us/status/feed/`
- Public RSS feed with the last ~12 hours of items.
- `ServiceTag` set to `Azure OpenAI` / `Azure AI` respectively; we match against title, description and category fields.
- Severity is inferred from keywords in the title/description because Azure's feed has no structured severity field.
- Limited historical depth — once an incident scrolls off the 12-hour window, it's gone. Often shows "Insufficient history".

## Mistral AI

- **Runs a Checkly-hosted status page.** `status.mistral.ai` is a Nuxt single-page app; the old `https://status.mistral.ai/api/v2/summary.json` URL now returns the SPA's HTML "Page not found" template.
- There *is* a data path, but it is an undocumented multi-step internal API: `POST /api/status-page-resolver` with an empty body `{}` resolves the page via the `Host` header — but it returns only page *metadata* (id, name, theme; no status, components or incidents). The actual status data is fetched by a separate route buried in one of dozens of lazy-loaded Nuxt chunks. Reverse-engineering a fragile internal API for one provider was judged not worth it.
- Marked `ParserKind.Unsupported`: `StatusFetcher` short-circuits the fetch and the provider shows up as "Unknown" with `Insufficient history` for all SLA windows. Honest "we don't know" beats a fake 100 %. If Checkly ships a documented public feed, add a parser and swap `FetchUrl`.

## Hugging Face

- **Migrated to Better Stack** (formerly Better Uptime). `FetchUrl` = `https://status.huggingface.co/index.json`, parser = `BetterStack`.
- `index.json` is a JSON:API document that carries *both* the live state and ~90 days of per-resource daily uptime history, so the same endpoint feeds the live parser **and** `HistoryImporter.ImportBetterStackAsync` — no separate archive fetch.
- `data.attributes.aggregate_state` → overall status; each `included` entry of type `status_page_resource` → a sub-component with its own `status` and a `status_history` array of `{day, status, downtime_duration, maintenance_duration}` records (durations in seconds).
- The importer turns every non-operational day into an interval and additionally records one Operational-severity "coverage marker" at the start of the history span — so a fully-healthy provider still anchors its SLA windows instead of falling back to "Insufficient history". The same outage often appears under several resources; that is fine, `UptimeCalculator` merges overlapping intervals before summing downtime.
- The old `/api/v2/summary.json` returns HTML. There is also a `feed.rss` with paired "X went down" / "X recovered" items, but `index.json` is richer (it has the durations) so the RSS feed is not used.

## Perplexity

- **Migrated off Atlassian Statuspage to Instatus.** `FetchUrl` = `https://status.perplexity.com/summary.json`, parser = `Instatus`.
- `summary.json` reports `page.status` (`UP` / `HASISSUES` / `UNDERMAINTENANCE`) plus `activeIncidents` / `activeMaintenances` arrays. When the page has issues, severity is refined from the worst active incident's `impact` (`MINOR` / `MAJOR` / `CRITICAL`).
- **Instatus exposes no public incident-history endpoint** — `/v2/incidents.json`, `/history.json`, `/feed.rss` and `/feed.atom` all 404; `/v2/components.json` works but lists components only, no history. So `HistoryImporter` imports nothing for Instatus providers and Perplexity's SLA is built purely from live observation (the `firstSeen` timestamp + transitions seen between polls). Shows "Insufficient history" until the app has watched long enough — honest.
- The old `/api/v2/summary.json` still responds, but with an 82-byte stub (`{"page":{...,"status":"UP"}}`) that the previous Statuspage parser mapped to "Operational" only by accident — the `Instatus` parser reads the real shape.

## Groq

- Endpoint: `https://groqstatus.com/api/v2/summary.json`
- Standard Statuspage, ~20 components, ~25 historical incidents

## Cohere

- Endpoint: `https://status.cohere.com/api/v2/summary.json`
- Standard Statuspage, ~24 components, ~24 historical incidents back to ~2024-12

## DeepSeek

- **Custom-domain `status.deepseek.com` is hosted in cn-beijing behind Alibaba's CDN. Windows SChannel TLS clients (.NET HttpClient, curl on Windows) get their TCP connection reset at the TLS handshake — likely TLS-fingerprint anti-bot filtering.** OpenSSL clients connect fine, which proves it's a fingerprint issue, not a network block.
- **Fix in place: we point `FetchUrl` at the underlying Atlassian endpoint `https://deepseek.statuspage.io/api/v2/summary.json` instead.** Identical data, reachable from anywhere on Windows.
- 2 components reported: `API 服务 (API Service)` + `网页对话服务 (Web Chat Service)`. We render the names as-is.
- ~50 historical incidents back to ~2024-09 — best historical coverage of any provider in the catalogue.

## xAI

- Endpoint: `https://status.x.ai/feed.xml` — xAI custom RSS, not Atlassian.
- The feed has ~90 items, ALL resolved, categorised `(available, resolved)`. The category vocabulary tells you the *current* state, NOT the severity during the incident.
- **Severity is inferred from the title text** in `HistoryImporter.InferXaiSeverity`:
  - `unavailable` / `outage` → `MajorOutage`
  - `intermittent` / `disruption` / `failure` → `PartialOutage`
  - `elevated` / `errors` / `slow` / `losing` → `Degraded`
  - `maintenance` → `Maintenance`
  - test fixtures (`Test+Incident`) → filtered out
- The description embeds a "Resolved: <RFC1123 date>" line for resolved incidents — we extract it as the `End` timestamp.
- Healthy historical coverage: 90+ incidents going back ~16 months.

## Replicate

- Endpoint: `https://www.replicatestatus.com/api/v2/summary.json`
- Standard Statuspage, ~13 components, ~20 historical incidents

## MiniMax · SiliconFlow — Statuspage providers with an empty incident archive

- Both run a standard Atlassian Statuspage, so the live `summary.json` parse works normally. But their `/api/v2/incidents.json` is **empty** — they have never logged a formal incident — so the normal history importer has nothing to back-fill and every SLA window used to read "Insufficient history".
- The status page itself *does* publish history: the per-day "uptime showcase" bars. `HistoryImporter.ImportUptimeShowcaseAsync` is the fallback that kicks in when `incidents.json` yields zero qualifying incidents:
  - Each `<rect class="uptime-day component-X day-N">` in the page HTML is one calendar day; the `fill` colour sits on the page's green→yellow→red uptime gradient.
  - The exact green / red / no-data hex values come from the page's own `history.json` (`css_greens` / `css_reds` / `css_no_data`) — they are themeable per page, so never hard-code them.
  - `day-N` is a *relative* index (`day-maxN` == today); it is resolved to an absolute UTC date so the synthesised `IncidentId` (`sp-uptime-{provider}-{component}-{date}`) is stable across re-imports.
  - The bars carry **no duration**, so each off-green day becomes a nominal one-hour interval. Red-half days → Partial Outage (counts toward the SLA); green-yellow-half days → Degraded (timeline only). An Operational coverage marker is recorded at the earliest monitored day.
- This is an **approximation** — honest and intentionally conservative, never a misleading 100 %. For MiniMax it currently yields ~97–98 % over 7-/30-day windows; the 90-day window correctly stays "Insufficient history" because MiniMax's page only goes back ~44 days.
- The fallback only runs when `incidents.json` is empty, so providers with a real incident archive (OpenAI, Anthropic, …) are completely unaffected.

## Adding a new provider

1. Add an entry to the `All` list in `Services\ProviderRegistry.cs`.
   - Pick a stable lowercase `Id` (used in config + API paths).
   - Set `IsDefault: true` if you want it enabled by default for new users.
   - For `Statuspage`: `FetchUrl` = the Statuspage's `/api/v2/summary.json`.
   - For `GoogleCloud` / `Azure`: set `ServiceTag` to the product name fragment that appears in the upstream feed.
2. If the provider doesn't use Statuspage / Google Cloud / Azure / xAI's exact shapes, you'll need a new `ParserKind` + parser implementation. Wire it into `Services\Parsers\ParserFactory.cs` and `Services\HistoryImporter.ImportProviderAsync`.
3. Test the live fetch (`StatuspageParser` etc.) and the history import (`HistoryImporter`) end-to-end before shipping.

## Adding alternate parsers

Seven parser families exist today: `Statuspage`, `GoogleCloud`, `Azure`, `XaiRss`, `Instatus`, `BetterStack`, `Unsupported`. If a provider uses none of these shapes:

1. Add a new `ParserKind` enum value in `Models\Provider.cs`.
2. Implement `IProviderParser` in `Services\Parsers\YourParser.cs`. Never throw on malformed input — classify failures as `Status.Unknown` via `ProviderStatus.Unknown`.
3. Register it in `Services\Parsers\ParserFactory.For`.
4. If the family has a history source, add an `ImportYourFamilyAsync` method in `Services\HistoryImporter` returning the count of imported intervals, and wire it into `HistoryImporter.ImportProviderAsync`. If it has no history source (like `Instatus`), let it fall through to the `_ =>` default and the SLA builds from live observation only.

If the provider publishes *no* machine-readable feed at all, don't write a parser — set its `Parser` to `ParserKind.Unsupported`. `StatusFetcher` short-circuits the fetch (no HTTP call, no `firstSeen` timestamp) and the provider is reported honestly as "Unknown". This is the right call for JavaScript single-page status pages whose data only loads via in-browser scripts (Mistral's Checkly page, Zhipu's Vue app).
