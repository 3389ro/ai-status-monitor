# AI Status Monitor — Provider notes

Per-provider notes and known issues. Read this before touching `Services\ProviderRegistry.cs` or the parsers — every entry in the catalogue has a different shape and most of them have quirks.

## Parser families

| Parser | Used by | Source format |
|---|---|---|
| `Statuspage` | OpenAI · Anthropic · DeepSeek · Groq · Cohere · Perplexity · Replicate · Mistral · Hugging Face | Atlassian `summary.json` (current state + components + incidents) + `/api/v2/incidents.json` (archive) |
| `GoogleCloud` | Google AI Studio / Gemini · Vertex AI | `https://status.cloud.google.com/incidents.json` filtered by `ServiceTag` |
| `Azure` | Azure OpenAI · Azure AI Foundry | `https://azurestatuscdn.azureedge.net/en-us/status/feed/` (RSS) filtered by `ServiceTag` |
| `XaiRss` | xAI | `https://status.x.ai/feed.xml` (RSS, all resolved) |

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

- **Migrated off Atlassian Statuspage to a custom static page.** No JSON or RSS endpoint is publicly available at `https://status.mistral.ai/` — every API-like path returns the HTML "Page not found" template.
- We left it in the catalogue using the old Statuspage URL; the parser fails fast, the provider shows up as "Unknown" status with `Insufficient history` for all SLA windows.
- Honest "we don't know" beats fake 100 %. If Mistral re-publishes a feed at some point, swap `FetchUrl` and we'll start collecting again.

## Hugging Face

- Same story as Mistral — migrated to a custom static page. `https://status.huggingface.co/api/v2/summary.json` returns HTML.
- They do publish an Atom-style feed at `https://status.huggingface.co/feed.atom` (actually RSS 2.0 inside) with paired "X went down" / "X recovered" items, but it would require a dedicated parser (pair items by GUID to form intervals). Not yet implemented.
- Currently shows "Unknown" / "Insufficient history". A future iteration could add a paired-RSS parser to recover this.

## Groq

- Endpoint: `https://groqstatus.com/api/v2/summary.json`
- Standard Statuspage, ~20 components, ~25 historical incidents

## Perplexity

- Endpoint: `https://status.perplexity.com/api/v2/summary.json`
- Standard Statuspage; current archive can be quite small (~0–5 incidents) — when there are 0 imported and the app hasn't observed long enough, shows "Insufficient history" honestly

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

## Adding a new provider

1. Add an entry to the `All` list in `Services\ProviderRegistry.cs`.
   - Pick a stable lowercase `Id` (used in config + API paths).
   - Set `IsDefault: true` if you want it enabled by default for new users.
   - For `Statuspage`: `FetchUrl` = the Statuspage's `/api/v2/summary.json`.
   - For `GoogleCloud` / `Azure`: set `ServiceTag` to the product name fragment that appears in the upstream feed.
2. If the provider doesn't use Statuspage / Google Cloud / Azure / xAI's exact shapes, you'll need a new `ParserKind` + parser implementation. Wire it into `Services\Parsers\ParserFactory.cs` and `Services\HistoryImporter.ImportProviderAsync`.
3. Test the live fetch (`StatuspageParser` etc.) and the history import (`HistoryImporter`) end-to-end before shipping.

## Adding alternate parsers

The four parser families above don't cover all shapes (Mistral's pure-HTML page, Hugging Face's paired-RSS feed). If you implement a new family:

1. Add a new `ParserKind` enum value in `Models\Provider.cs`.
2. Implement `IProviderParser` in `Services\Parsers\YourParser.cs`.
3. Register it in `Services\Parsers\ParserFactory.For`.
4. Add a matching `ImportYourFamilyAsync` method in `Services\HistoryImporter` returning the count of imported intervals.
5. Wire it in `HistoryImporter.ImportProviderAsync`.
