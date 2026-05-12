# Security policy

## Supported versions

The current release on the [Releases page](https://github.com/3389ro/ai-status-monitor/releases) is the supported version. Older tagged versions are kept for historical reference but do not receive security fixes — please upgrade.

| Version | Supported          |
|---------|-------------------|
| 1.0.x   | ✅ Latest          |
| < 1.0   | ❌ Please upgrade   |

## Reporting a vulnerability

**Do not open a public issue for security-related reports.**

Email **office@3389.ro** with:

1. A clear description of the issue and the version affected.
2. Steps to reproduce (if applicable, a minimal proof-of-concept).
3. The impact you believe the issue has.
4. Your name / handle if you want to be credited in the release notes.

We aim to acknowledge a report within **two business days** and to ship a fix or mitigation within **30 days** of confirmation, depending on severity and complexity.

## What's in scope

In-scope reports include:
- Authentication / authorisation bypass on the local HTTP API (`/api/*`).
- Bearer-token leakage in logs, error responses or the configuration UI.
- Rate-limit bypass or denial-of-service against the local listener.
- Memory-safety or deserialisation issues in the Statuspage / Google Cloud / Azure / xAI feed parsers (malicious upstream payload).
- Privilege escalation via the registry "Start with Windows" toggle.
- Sensitive data leak from `%APPDATA%\AIStatusMonitor\` (config, history, tokens).
- Webhook payload injection allowing an attacker to forge outbound POST bodies through an upstream feed.

## What's out of scope

- Issues that require a malicious local user with admin rights on the same machine.
- Reports about an AI provider's official status feed itself (those go to the provider).
- Self-XSS in the Swagger UI when you paste your own malicious token.

## Responsible disclosure

We follow coordinated disclosure: please give us a reasonable window (typically 30–90 days) to ship a fix before public disclosure. We're happy to acknowledge researchers in release notes — let us know if you want to be named.
