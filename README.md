# AI Status Monitor

**Desktop console that monitors the official status pages of every major AI provider.**
C# · .NET 10 · WPF · Single-file portable `.exe` · No installer · No telemetry · No AI API keys.

[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE.txt)
[![Platform: Windows 10/11 x64](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011%20x64-0078D6)](https://3389.ro/tools/aistatusmonitor)
[![Latest: 1.0.3](https://img.shields.io/badge/Latest-1.0.3-B4E04A)](https://github.com/3389ro/ai-status-monitor/releases/latest)

Maintained by [3389 Software Outsourcing](https://3389.ro). Open source under the MIT License — see [`LICENSE.txt`](LICENSE.txt) and [`NOTICE.txt`](NOTICE.txt) for third-party attributions.

**Latest binary:** [Releases page](https://github.com/3389ro/ai-status-monitor/releases/latest) → `AIStatusMonitor.exe` (72 MB, bundled .NET 10 runtime)
**Product page:** [3389.ro/tools/aistatusmonitor](https://3389.ro/tools/aistatusmonitor)

---

## What it does

Polls each enabled AI provider's official status endpoint at a user-configured interval (default 60 s), normalises the response into a six-class `Status` (`Operational`, `Degraded`, `Partial Outage`, `Major Outage`, `Maintenance`, `Unknown`), computes 7- / 30- / 90-day SLA, and surfaces transitions through Windows toasts, a system-tray icon, a sticky widget, and an outbound webhook.

It is **not** an AI testing or benchmarking tool. It never sends synthetic AI requests, never accepts customer API keys, never reads prompts / responses / tokens. It reads only public, anonymous status feeds.

---

## Providers (18 out of the box)

| Family | Providers | Feed format |
|---|---|---|
| Atlassian Statuspage (`summary.json`) | OpenAI · Anthropic Claude · Groq · Cohere · DeepSeek\* · Replicate · Moonshot AI / Kimi · MiniMax · SiliconFlow | Statuspage |
| Google Cloud Status (`incidents.json`) | Google Gemini / AI Studio · Google Vertex AI | GoogleCloud |
| Azure status RSS | Azure OpenAI · Azure AI Foundry | Azure |
| xAI custom RSS | xAI | XaiRss |
| Instatus (`summary.json`) | Perplexity | Instatus |
| Better Stack (`index.json`) | Hugging Face | BetterStack |
| Unsupported (no public feed) | Mistral AI · Zhipu AI / GLM | reported as Unknown |

\* DeepSeek's custom-domain `status.deepseek.com` is behind a TLS-fingerprint anti-bot for Windows SChannel clients. The application reads the underlying `deepseek.statuspage.io` endpoint instead — identical data, reachable from anywhere.

Mistral and Zhipu publish JavaScript single-page apps with no machine-readable JSON / RSS endpoint. They are listed in the catalogue for completeness and reported honestly as "Unknown" rather than fabricated data.

---

## Features

### Status, SLA & history
- **Six-class normalised `Status`** — consistent across every provider regardless of upstream vocabulary.
- **Historical incident import on first launch** — ~50 incidents per provider get back-filled so SLA percentages start with real data rather than waiting weeks of local observation.
- **SLA via interval merging, not event-walking** — overlapping component-level incidents are merged before computing downtime, so the same outage covered by two component reports does not double-count.
- **Coverage check** — if the earliest recorded data point doesn't cover at least 80 % of the requested window, the SLA field returns `null` (Insufficient history) rather than a misleading 100 %.
- **Outage-only SLA penalty** — only `Partial Outage` and `Major Outage` deduct from the headline percentage. `Degraded` and `Maintenance` are tracked but do not subtract — matches industry convention.
- **Per-window trend arrows** — each of 7- / 30- / 90-day windows is compared against the same-length window immediately before it.

### UI
- Polished dashboard with hero **Overall AI Health** card, six tinted KPI tiles and a premium provider-row layout.
- 90-day daily-bucket sparkline beneath each provider.
- Per-provider component drilldown (e.g. `claude.ai`, `Claude Code`, `console.anthropic.com`).
- **Sticky mode** — frameless, always-on-top widget pinned top-right of the primary display.
- System tray icon whose colour reflects the worst observed status.
- Two themes — polished light + NOC-style dark.
- **8 UI languages** with runtime switching (English, Română, Español, Português, Français, Deutsch, Italiano, 中文).

### Local HTTP API + Swagger UI
- Local listener bound to `127.0.0.1:12100`. Swagger UI at `/docs`.
- Endpoints: `/api/health`, `/api/status`, `/api/providers`, `/api/config`, `/api/refresh-now`, `/api/history`, `/api/sla`, `/api/incidents`, `/api/components/{id}`, `/api/diagnostics`.
- Bearer-token auth (auto-generated on first run), per-IP rate limit, IP whitelist / blacklist.
- Best-practice defaults out of the box.

### Notifications & integration
- Windows toast notifications on every status transition.
- Outbound webhook (JSON POST) — payload compatible with Slack / Microsoft Teams / Discord / Zapier / Make / n8n / PagerDuty (via small relay).
- "Start with Windows" toggle.

### Privacy
- **No AI API keys are accepted, stored or used.**
- **No prompts, responses, tokens or AI traffic are ever read or stored.**
- All configuration and history files live under `%APPDATA%\AIStatusMonitor\` on the local machine.
- See [`docs/PROVIDERS.md`](docs/PROVIDERS.md) for per-provider feed URLs.

---

## Quick start

1. Download `AIStatusMonitor.exe` from the [Releases page](https://github.com/3389ro/ai-status-monitor/releases/latest).
2. Double-click. No installer, no .NET runtime required — the runtime is bundled inside the single-file executable.
3. On first launch the application back-fills incident history for every provider that supports it.
4. Configuration lives in `%APPDATA%\AIStatusMonitor\config.json` — plain JSON, easy to edit or move between machines.
5. Swagger UI: `http://127.0.0.1:12100/docs`.

Verify the binary against the SHA-256 sidecar published on the Releases page:

```powershell
Get-FileHash AIStatusMonitor.exe -Algorithm SHA256
```

---

## Build from source

Requires the .NET 10 SDK.

```bat
build-release.bat
```

Produces `AiMonitor\publish\AIStatusMonitor.exe` — a 72 MB single-file self-contained `.exe`.

For the portable folder variant (separate DLLs in a folder, no self-extract):

```bat
publish-portable.bat
```

See [`docs/BUILD.md`](docs/BUILD.md) for the full toolchain setup and troubleshooting.

---

## Repository layout

```
ai-status-monitor/
├── README.md            ← you are here
├── CHANGELOG.md         ← version-by-version notes
├── LICENSE.txt          ← MIT
├── NOTICE.txt           ← third-party attributions (.NET 10, CommunityToolkit.Mvvm, provider feeds)
├── SECURITY.md          ← reporting a security issue
├── CONTRIBUTING.md      ← how to contribute
├── docs/
│   ├── ARCHITECTURE.md  ← high-level component overview
│   ├── API.md           ← HTTP API + Swagger reference
│   ├── PROVIDERS.md     ← per-provider notes and quirks
│   └── BUILD.md         ← build / publish instructions
├── AiMonitor/           ← C# / WPF project
│   ├── Api/             ← HttpListener server + Swagger + OpenAPI
│   ├── Converters/      ← WPF value converters
│   ├── Models/          ← Status / Provider / ProviderStatus / ...
│   ├── Services/        ← Fetcher / Importer / Calculator / Notifier / Localization / Parsers
│   ├── Theme/           ← Tokens.Light/Dark.xaml + Styles.xaml + ThemeManager.cs
│   └── ViewModels/
├── build-release.bat
└── publish-portable.bat
```

Versions are tracked through Git tags. Each tag has a corresponding [GitHub Release](https://github.com/3389ro/ai-status-monitor/releases) with the binary, SHA-256 sidecar and release notes.

---

## Built by

[3389 Software Outsourcing](https://3389.ro) — senior-level custom software, IT infrastructure and data platforms. Bucharest, Romania.

AI Status Monitor is a free, open-source tool. If your team needs a customised variant (private status pages, deeper integration with your monitoring stack, embedded use inside a larger product), [get in touch](https://3389.ro/contact).
