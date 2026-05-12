---
name: Feature request
about: Suggest a new capability for AI Status Monitor
title: '[Feature] '
labels: enhancement
assignees: ''
---

## The use case

(Describe the situation where this would help. "Our SRE team needs..." beats "It would be nice to...".)

## What you'd like AI Status Monitor to do

(Be concrete. UI mock, API endpoint, webhook payload — whatever applies.)

## New AI provider?

If you're requesting a new provider, please include:

- **Provider name:** (e.g. Some New AI Inc.)
- **Public status feed URL:** (e.g. `https://status.someai.example/api/v2/summary.json`)
- **Feed family:** Atlassian Statuspage / Google Cloud / Azure RSS / custom (specify)
- **Whether the provider publishes historical incident data** (we want SLA from day one, not weeks of local observation).

## Why this fits AI Status Monitor

We prefer additions that:

- Read **public** feeds — no customer API keys, no synthetic AI traffic.
- Don't require admin rights or external services.
- Don't add network telemetry to / from the tool itself.

If your request needs any of those, please flag it — we may still help, but the privacy contract in [`CONTRIBUTING.md`](../../CONTRIBUTING.md) is firm.
