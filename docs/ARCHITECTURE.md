# AI Status Monitor — Architecture

## High-level component diagram

```
┌──────────────────────────────────────────────────────────────────┐
│                          MainWindow (WPF)                        │
│         menu bar · toolbar · hero card · KPI grid                │
│         provider rows w/ SLA cards + sparkline                   │
└───────────┬──────────────────────────────────┬───────────────────┘
            │ MVVM binding                      │
            ▼                                   ▼
┌───────────────────────┐         ┌─────────────────────────────┐
│   MainViewModel       │         │  LocalizationManager        │
│ • Providers (rows)    │◄────────│  • 8 languages              │
│ • Overall summary     │         │  • Indexer-based binding    │
│ • Trend stats         │         │  • Live language switch     │
└───────────┬───────────┘         └─────────────────────────────┘
            │ subscribes to Refreshed
            ▼
┌──────────────────────────────────────────────────────────────────┐
│                       StatusFetcher                              │
│  scheduler loop · per-provider parallel fetch · transition       │
│  detection · live-interval tracking in IncidentLog               │
└──┬──────────┬──────────┬──────────┬──────────┬───────────┬──────┘
   │          │          │          │          │           │
   ▼          ▼          ▼          ▼          ▼           ▼
 Notifier  Toast       Webhook   HistoryLog IncidentLog UptimeCalc
   │       Notifier    Sender    (audit)    (intervals) (SLA + trend)
   │          │          │           ▲           ▲
   │          │          │           │           │
   ▼          ▼          ▼           │           │
 SystemSnd  Windows    HTTP POST     │           │
            toast      to user URL   │           │
                                     │           │
              ┌──────────────────────┴───────────┘
              │
              ▼
     ┌────────────────────┐    one-shot at startup
     │  HistoryImporter   │    re-import on next launch
     │  (Statuspage/GCP/  │    if previous attempt returned 0
     │   Azure/xAI)       │
     └────────────────────┘
                  ▲
                  │
        ┌─────────┴───────────┐
        │  ProviderRegistry   │  static catalogue of 14 providers
        └─────────────────────┘  · ID / Name / FetchURL / Parser
                                 · ServiceTag (Google, Azure)

┌──────────────────────────────────────────────────────────────────┐
│                          ApiServer                               │
│ HttpListener on 127.0.0.1:12100                                  │
│ • /api/health · /api/status · /api/sla · /api/incidents          │
│ • /api/components · /api/config · /api/history · /api/diagnostics│
│ • /docs (Swagger UI) + /api/openapi.json                         │
│ middleware: IP whitelist/blacklist · rate-limit · bearer-token   │
└──────────────────────────────────────────────────────────────────┘

┌──────────────────────────────────────────────────────────────────┐
│        StickyWindow    ApiConfigWindow    SettingsWindow         │
│        AboutWindow     (extra UI surfaces, same VM/binding)      │
└──────────────────────────────────────────────────────────────────┘
```

## Data flow

1. **Poll cycle** (every `RefreshSeconds`, configurable, default 60 s):
   - `StatusFetcher.Loop` selects enabled providers from config.
   - In parallel, `FetchOne` issues an HTTP GET to the provider's machine-readable endpoint with a 15 s timeout and a 5 MiB hard body cap.
   - The response is dispatched to the parser type declared in the registry (`Statuspage` / `GoogleCloud` / `Azure` / `XaiRss`).
   - Each parser returns a normalised `ProviderStatus`: status enum, description, incident title, maintenance title, last update timestamp, source URL, plus a `Components` list for Statuspage providers.

2. **Transition detection**:
   - The fetcher diffs the new snapshot against the previous one.
   - For each provider whose status changed, it:
     - appends an audit entry to `HistoryLog` (`history.json`),
     - opens / closes a live interval in `IncidentLog` (`incidents.json`),
     - asks `WebhookSender.OnTransitionAsync` to fire (if configured),
     - asks `ToastNotifier.OnTransition` to show a Windows toast (if enabled),
     - if the new status is non-operational, asks `Notifier.OnDowngrade` to play the system sound.

3. **Historical import** (once on first launch, then never unless data is wiped):
   - `HistoryImporter.ImportPendingAsync` runs in the background.
   - For each provider not already flagged as imported AND with 0 intervals in `IncidentLog`, it fetches the provider's incident archive:
     - **Statuspage**: `/api/v2/incidents.json` (last ~50 incidents)
     - **Google Cloud**: `incidents.json` filtered by `ServiceTag`
     - **Azure**: status RSS feed, last 12 hours
     - **xAI**: full `feed.xml` (~90 resolved items, severity inferred from title)
   - Imported intervals are upserted into `IncidentLog` (dedup on `IncidentId`).
   - Provider is flagged as imported in `config.json` only when ≥ 1 interval was retrieved (zero-result imports retry on next launch).
   - When the import task finishes, it triggers `_fetcher.RefreshNow()` so the UI repaints with the freshly-imported data without waiting for the next poll.

4. **SLA computation** (`UptimeCalculator`):
   - `Compute(providerId, currentStatus, window)` returns a `double?`:
     - First checks coverage: if our earliest data point doesn't cover at least 80 % of the requested window, returns `null` ("Insufficient history").
     - Filters `IncidentLog` to intervals overlapping the window AND with severity in `SlaDowntimeSeverities` (default: `PartialOutage` + `MajorOutage` only).
     - Clips intervals into the window, merges overlapping intervals (sweep-line in `MergedTicks`).
     - Folds the live observation into the tail if the provider is currently down and no recorded interval covers "now".
     - Returns `100 × (totalTicks − mergedDownTicks) / totalTicks`.
   - `ComputePrevious` runs the same computation over `[now − 2·window, now − window)` for the trend arrows.
   - `DailyTimeline` produces 90 daily buckets for the sparkline — each bucket = worst severity that day, gray for days before our earliest known data point.

5. **HTTP API** runs in parallel:
   - `ApiServer.AcceptLoop` accepts connections on `127.0.0.1:12100`.
   - Each request is dispatched on a thread-pool task.
   - Middleware order: IP whitelist → IP blacklist → rate limiter → bearer token (unless path is in the `PublicPaths` set).
   - Routes are handled inline (small switch on `(Method, Path)`).
   - The same in-memory snapshot used by the UI is what the API returns — they share `_fetcher.Snapshot()`.

## Threading model

- **UI thread**: WPF dispatcher. All ObservableObject mutations happen here (forwarded via `Application.Current.Dispatcher.Invoke` from the fetcher's `Refreshed` callback).
- **Fetcher loop**: a single background task that owns the polling cadence + the snapshot mutex.
- **API listener**: one accept-loop task + per-request worker tasks from the thread pool.
- **HistoryImporter**: a single one-shot task spawned at startup.
- **Persistence (`HistoryLog`, `IncidentLog`)**: writes are serialised behind a per-log `lock`; the actual disk write happens in a background `Task.Run` so the fetcher never blocks on I/O.

## Key design decisions

| Decision | Why |
|---|---|
| Self-contained single-file publish | The user wants a portable `.exe` they can copy anywhere. The 72 MB price tag is fine; the alternative (framework-dependent + ".NET install" dialog on their target machines) was repeatedly painful in early iterations. |
| `HttpListener` instead of Kestrel | Zero ASP.NET dependency, smaller surface, sufficient for a localhost-only embedded backend. |
| Interval-based incident model (not event log) | Initial implementation walked an event list and produced wrong SLA numbers when component-level incidents overlapped. The interval merge gets the right answer the first time. |
| Coverage check before publishing SLA | Showing 100 % for a provider with zero observation history is dishonest. Users called this out — we now show "Insufficient history". |
| `LocalizationManager` indexer + `PropertyChanged("Item[]")` | Lightest possible runtime i18n that integrates cleanly with WPF binding. No satellite assemblies, no .resx generation step, language switches at runtime. |
| Two persistence files (`history.json` + `incidents.json`) | `history.json` is a human-readable audit trail of state transitions; `incidents.json` is the structured input for SLA arithmetic. Different shapes, different lifecycles. |
| `DeepSeek` uses `deepseek.statuspage.io`, not the custom domain | Windows SChannel can't TLS-handshake with the Beijing-hosted CDN front. Documented as a per-provider quirk in `PROVIDERS.md`. |
| Trend arrows use a ±0.05 pp dead-band | Stops the arrow from flickering between ↑ and → on tiny noise. |
