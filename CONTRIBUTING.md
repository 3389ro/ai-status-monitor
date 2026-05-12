# Contributing to AI Status Monitor

Thanks for taking a look. AI Status Monitor is maintained by [3389 Software Outsourcing](https://3389.ro); contributions are very welcome but please read this short page first so we're aligned on the basics.

## Quick checklist

- File an [issue](https://github.com/3389ro/ai-status-monitor/issues) before sending a large PR — it's the fastest way to confirm we'll merge it.
- Keep PRs focused. One change per PR.
- Match the existing code style (C# 12, MVVM via `CommunityToolkit.Mvvm`, no business logic in code-behind, all I/O async).
- Include test evidence in the PR description (manual is fine).
- By contributing you agree that your contribution is licensed under the MIT License (the project licence), and you confirm you have the right to license it that way.

## Bug reports

Use the [Bug report](https://github.com/3389ro/ai-status-monitor/issues/new?template=bug_report.md) template. Include at minimum:

- AI Status Monitor version (visible in About dialog).
- Windows version (`winver`).
- The provider where the issue shows up (if applicable).
- What you expected vs what happened.
- Relevant lines from `%APPDATA%\AIStatusMonitor\AiMonitor.log` if the issue is in the fetcher or parser.
- Sanitise any bearer tokens before pasting.

## Feature requests

Open an issue with the **enhancement** label. We're particularly interested in:
- New AI provider integrations (please include the public status-feed URL).
- New parser families when an existing provider migrates feed formats.
- Additional webhook integration formats (please link to the target's inbound-webhook spec).
- Additional UI languages (we already ship 8 — add a `LocalizationManager` entry + the keys).

## Pull requests

1. Fork the repo, create a feature branch (`git checkout -b feat/short-description`).
2. Make your change inside `AiMonitor/`. Don't commit `bin/`, `obj/`, `publish/` (gitignored).
3. Build locally with `build-release.bat` and confirm `AIStatusMonitor.exe` runs.
4. If you added a provider, also add a `PROVIDERS.md` section describing the feed.
5. If you changed the API surface, regenerate `OpenApiSpec.cs` and update `docs/API.md`.
6. Add a `CHANGELOG.md` entry under an `[Unreleased]` section at the top.
7. Submit the PR. CI is currently manual; we'll build and review on our side.

## Privacy contract — non-negotiable

This is the core promise of AI Status Monitor:

- **No AI API keys are accepted, stored, or used.**
- **No prompts, responses, tokens or AI traffic are ever read or stored.**
- **No telemetry. Ever.**

If your PR would touch any of those — even with the best intentions ("let's add an optional telemetry opt-in for crash reports") — please raise an issue first and expect a long discussion. We don't want to break the contract.

## Code of conduct

Be kind, stay technical, assume the other person is trying to help. We follow the spirit of the [Contributor Covenant](https://www.contributor-covenant.org/version/2/1/code_of_conduct/) without formally adopting it.

## Security issues

**Do not file a public issue.** See [`SECURITY.md`](SECURITY.md) — we use coordinated disclosure with `office@3389.ro`.

## Licence and attribution

AI Status Monitor is MIT-licensed. AI provider names, integration targets (Slack / Teams / Discord / Zapier / Make / PagerDuty) and underlying packages (.NET 10, CommunityToolkit.Mvvm, System.Text.Json) are property of their respective owners — see [`NOTICE.txt`](NOTICE.txt) for the full attribution statement.
