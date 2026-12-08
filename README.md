<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="Assets/logo-dark.avif">
  <source media="(prefers-color-scheme: light)" srcset="Assets/logo.avif">
  <img alt="AI-USAGE Logo" src="Assets/logo.avif" width="320">
</picture>

# AiUsageTray

![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
![WPF](https://img.shields.io/badge/WPF-Windows_10%2F11-0078D4?style=for-the-badge&logo=windows&logoColor=white)
![C#](https://img.shields.io/badge/C%23-12-239120?style=for-the-badge&logo=csharp&logoColor=white)
[![Microsoft Store](https://img.shields.io/badge/Microsoft_Store-0078D4?style=for-the-badge&logo=microsoft&logoColor=white)](https://apps.microsoft.com/detail/9PN5L4H8RQLF)

### AI usage at a glance, from the Windows system tray

Keep an eye on available quotas and reset times for your AI coding tools
without keeping their dashboards open.

</div>

![Illustration of the AiUsageTray flyout with example quota values](docs/images/usage-preview.avif)

*Illustration with example values; available rows and metrics depend on your accounts and local data.*

## Features

- A single native system tray icon with two selectable styles (**Logo + Progress Bar** or **Circular Ring**) that dynamically displays the most-used available provider (below 100%, or 100% if all are exhausted).
- Switch between **% left (remaining)** and **% used** across the tray icon, progress bars, and `5h` / `weekly` bucket summaries.
- A compact flyout shows usage, progress bars, per-bucket reset times, and source/last-checked details when available.
  Disabled and unconfigured providers are hidden.
- Integrations for Claude, GitHub Copilot, Cursor, Codex / ChatGPT, and
  Antigravity / Gemini, with official brand logos. Some sources provide activity counts rather than quota percentages.
- Antigravity's local service can show **Gemini Models** and **Claude & GPT
  Models** as separate rows with both `5h` and `weekly` windows, automatically syncing when Antigravity starts.
- Optional Windows toast notifications at 80% and 95% thresholds.
- Automatic 5-minute refresh (with exponential backoff and last-known-result fallback on errors), incremental provider updates, refresh on demand, and dynamic local file watchers for Claude, Codex, and Antigravity.
- Native Windows 11 Fluent Settings window (matching your system Light/Dark theme) with visual style previews, provider toggles, startup with Windows, browser-cookie discovery, one-click GitHub Device Flow sign-in for Copilot, optional keys, and in-app GitHub release updates with SHA-256 verification and download progress.

## Install

- **Windows (Recommended):** [Get AiUsageTray on the Microsoft Store](https://apps.microsoft.com/detail/9PN5L4H8RQLF) (Store-signed, automatic updates, no SmartScreen warnings).
- **Windows & macOS (Direct Download):** Download the standalone Windows installer (`.exe`), portable `.zip`, or macOS `.dmg` from [GitHub Releases](https://github.com/PramudithaN/AiUsageTray/releases/latest).

> **macOS Gatekeeper (unsigned `.dmg`):** After dragging **AI Usage Tray.app** to `/Applications`, clear the macOS quarantine flag in Terminal:
> ```bash
> xattr -cr "/Applications/AI Usage Tray.app"
> ```
> Or try opening the app once, then go to **System Settings → Privacy & Security → Open Anyway**.

## Getting started

### Requirements

- Windows 10 version 2004 (build 19041) or later, or Windows 11.
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

### Build and run

From the repository root:

```powershell
dotnet restore
dotnet build -c Release
dotnet run -c Release
```

Click the tray icon to open the flyout. Use the refresh
and settings buttons in the flyout, or right-click the tray icon for the
context menu. Settings lets you pick the taskbar icon style, switch between
remaining vs. used %, choose providers, enable Windows startup, configure
notifications, and manage optional keys.

To publish a self-contained executable:

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

## Usage sources

| Integration | Sources used |
|---|---|
| Claude | Claude Code credentials, a browser session, or local Claude logs |
| GitHub Copilot | GitHub Device Flow sign-in, GitHub CLI token, or a personal access token |
| Cursor | Cursor browser session |
| Codex / ChatGPT | Local Codex session logs or a ChatGPT browser session |
| Antigravity / Gemini | Antigravity local quota service, cached state, local Gemini sessions, or a Gemini API key check |

Availability depends on the source and account. A local activity count or an
API-key connectivity check is not a quota percentage. When Antigravity's live
service is unavailable, the Gemini integration falls back to cached state,
local session counts, or the API-key check. A separate Claude / GPT row appears
only when that pool is reported by the live service.

## Build and test

Run the focused Antigravity quota checks:

```powershell
dotnet run --project Tests\AiUsageTray.Tests.csproj
```

To check a running Antigravity service instead, use:

```powershell
dotnet run --project Tests\AiUsageTray.Tests.csproj -- --live
```

## Project layout

| Path | Purpose |
|---|---|
| [`Models`](Models) | Settings and usage models |
| [`Services`](Services) | Provider integrations, polling, tray rendering, and local discovery |
| [`ViewModels`](ViewModels) | Flyout state |
| [`Views`](Views) | Flyout and settings windows |
| [`Tests`](Tests) | Focused Antigravity quota checks |

## Privacy and local data

AiUsageTray reads local credentials, session logs, cached state, and, when
enabled, browser cookies to discover usage. Provider integrations may send
credentials or session cookies to their respective provider APIs. The live
Antigravity integration reads local daemon metadata and connects to the
loopback service; it does not send its daemon token to a remote service.

Preferences are saved in `%APPDATA%\AiUsageTray\settings.json`. Optional API
keys are stored separately in a DPAPI-protected `secrets.bin` file scoped to
the current Windows user. Older plaintext keys in `settings.json` are migrated
to protected storage when the app loads them.

## Security & verification

- **No administrator privileges**: Runs with standard user permissions (`asInvoker`).
- **Microsoft Store signing**: Installs from the [Microsoft Store](https://apps.microsoft.com/detail/9PN5L4H8RQLF) are signed by Microsoft and do not trigger Windows SmartScreen warnings.
- **Release checksums**: Every GitHub Release includes `SHA256SUMS.txt` for verifying direct-download binaries.
- **VirusTotal scan (`v1.0.3`)**: [View VirusTotal report](https://www.virustotal.com/gui/file/e3d6b33265e3849e6f6bc669b1159a7a82832eb17b0853a5fad822a7ecfc689f) (SHA-256: `e3d6b33265e3849e6f6bc669b1159a7a82832eb17b0853a5fad822a7ecfc689f`).

## Contributing

Contributions are welcome! Please read [CONTRIBUTING.md](CONTRIBUTING.md) for setup
instructions, project rules, and commit guidelines before opening a pull request.
