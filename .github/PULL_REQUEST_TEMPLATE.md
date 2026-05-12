## Summary

(What does this PR change? One or two sentences.)

## Why

(What problem does it solve? Link the issue with `Fixes #N` if applicable.)

## Test evidence

- [ ] Built locally with `build-release.bat`
- [ ] `AIStatusMonitor.exe` launches without errors on Windows 10/11 x64
- [ ] If you touched a provider parser: ran a fresh launch and confirmed history backfill works
- [ ] If you touched the local API: hit `/api/health` and `/api/status` after rebuild
- [ ] Added a `CHANGELOG.md` entry under an `[Unreleased]` section at the top

## Privacy contract

- [ ] No new outbound network traffic beyond what was already there
- [ ] No prompts, responses, tokens or AI traffic are read, stored or transmitted
- [ ] No telemetry added

See [`CONTRIBUTING.md`](../CONTRIBUTING.md) — the privacy contract is non-negotiable.

## Notes for the reviewer

(Anything non-obvious — performance trade-offs, design alternatives you considered, edge cases the diff doesn't cover.)

## Licence

By submitting this PR I confirm my contribution is licensed under the MIT License (same as the project) and I have the right to license it that way.
