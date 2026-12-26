<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="Assets/logo-dark.avif">
  <source media="(prefers-color-scheme: light)" srcset="Assets/logo.avif">
  <img alt="AI-USAGE Logo" src="Assets/logo.avif" width="320">
</picture>

# AiUsageTray

![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
![WPF-UI Windows & macOS](https://img.shields.io/badge/WPF--UI-Windows_%26_macOS-0078D4?style=for-the-badge&logo=windows&logoColor=white)
![C#](https://img.shields.io/badge/C%23-12-239120?style=for-the-badge&logo=csharp&logoColor=white)
[![Microsoft Store](https://img.shields.io/badge/Microsoft_Store-0078D4?style=for-the-badge&logo=microsoft&logoColor=white)](https://apps.microsoft.com/detail/9PN5L4H8RQLF)

### AI usage at a glance, from the Windows system tray & macOS menu bar

Keep an eye on available quotas and reset times for your AI coding tools
without keeping their dashboards open.

</div>

![Illustration of the AiUsageTray flyout with example quota values](docs/images/usage-preview.avif)

*Illustration with example values; available rows and metrics depend on your accounts and local data.*

## Features

- Modern **Windows 11 Fluent Mica** UI built with **WPF + WPF-UI** on Windows, plus a native **Avalonia** menu bar app on macOS.
- A single system tray icon with two selectable styles (**Logo + Progress Bar** or **Circular Ring**) that dynamically displays the most-used available provider (below 100%, or 100% if all are exhausted).
- Switch between **% left (remaining)** and **% used** across the tray icon, progress bars, and `5h` / `weekly` limits.
- A clean, scroll-free dark flyout with uniform 3-line cards: high-priority **5-hour progress bar** (colored strictly by 5h usage), subtle inline **Weekly** status dot (`● Weekly XX%`), rich dark hover tooltips with full reset breakdowns, and dimmed **Limit reached** styling when a quota is exhausted. Disabled and unconfigured providers stay hidden.
- Integrations for **Claude Code**, **GitHub Copilot**, **Codex**, and **Antigravity / Gemini** (plus **Cursor** on macOS).
- Antigravity's local service shows **Gemini Models** and **Claude & GPT Models** as separate rows with both `5h` and `weekly` windows, automatically syncing when Antigravity starts.
- Optional Windows/macOS notifications at 80% and 95% usage thresholds.
- Automatic 5-minute refresh (with exponential backoff and last-known-result fallback on errors), refresh on demand, and scoped local file watchers for `~/.claude/projects`, `~/.codex/sessions`, and `~/.gemini/antigravity/daemon`.
- Native Settings window with tray icon style picker, provider toggles, official Microsoft Store `StartupTask` support (and `LaunchAgent` on macOS), one-click GitHub Device Flow sign-in for Copilot, optional keys, and SHA-256 verified GitHub updates (for unpackaged builds).

## Install

- **Windows (Recommended):** [Get AiUsageTray on the Microsoft Store](https://apps.microsoft.com/detail/9PN5L4H8RQLF) (Store-signed, automatic updates, no SmartScreen warnings).
- **Windows & macOS (Direct Download):** Download the standalone Windows installer (`.exe`), portable `.zip`, or macOS `.dmg` from [GitHub Releases](https://github.com/PramudithaN/AiUsageTray/releases/latest).

> **macOS Gatekeeper (unsigned `.dmg`):** After dragging **AiUsageTray.app** to `/Applications`, clear the macOS quarantine flag in Terminal:
> ```bash
> xattr -cr "/Applications/AiUsageTray.app"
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

To publish a self-contained single-file Windows executable:

```powershell
dotnet publish AiUsageTray.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true
```

To build the Microsoft Store `.msixbundle` (`StoreBuild=true`):

```powershell
.\packaging\msix\build-msix.ps1 -Version 1.2.1
```

## Usage sources

| Integration | Sources used |
|---|---|
| Claude Code | Local Claude Code credentials (`~/.claude/.credentials.json` or macOS Keychain) and `~/.claude/projects` logs |
| GitHub Copilot | One-click GitHub Device Flow sign-in, GitHub CLI (`gh`) token, or an optional personal access token |
| Codex | Local Codex CLI session logs (`~/.codex/sessions`) |
| Antigravity / Gemini | Antigravity local quota service, cached state, `~/.gemini` sessions, or an optional Gemini API key check |
| Cursor *(macOS only)* | Local Cursor browser session on macOS (not used on Windows) |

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
| [`AiUsageTray.Core`](AiUsageTray.Core) | Shared models, provider integrations, polling coordinator, and view models |
| [`Services`](Services) | Startup task, icon renderer, DPAPI secret store, and Windows notifications |
| [`Views`](Views) | WPF + WPF-UI Fluent Mica flyout and settings windows |
| [`AiUsageTray.Mac`](AiUsageTray.Mac) | macOS Avalonia menu bar app, LaunchAgent startup, and Keychain storage |
| [`Tests`](Tests) | Focused Antigravity quota checks |

## Privacy and local data

On Windows, AiUsageTray **never** reads Chrome or Edge browser cookies and **never** watches your user profile root folder. It reads only local AI tool folders (`~/.claude`, `~/.codex/sessions`, `~/.gemini`), `gh` CLI tokens, and official provider APIs. The live Antigravity integration reads local daemon metadata and connects strictly to the loopback service without sending its daemon token externally.

Preferences are saved in `%APPDATA%\AiUsageTray\settings.json`. Optional API keys and tokens are stored separately in a DPAPI-protected `secrets.bin` file scoped to the current Windows user (and in macOS Keychain on macOS). Older plaintext keys in `settings.json` are migrated automatically to protected storage.

## Security & verification

- **No administrator privileges**: Runs with standard user permissions (`asInvoker`).
- **Microsoft Store signing**: Installs from the [Microsoft Store](https://apps.microsoft.com/detail/9PN5L4H8RQLF) are signed by Microsoft and do not trigger Windows SmartScreen warnings.
- **Release checksums**: Every GitHub Release includes `SHA256SUMS.txt` for verifying direct-download binaries.
- **VirusTotal scan (`v1.0.3`)**: [View VirusTotal report](https://www.virustotal.com/gui/file/e3d6b33265e3849e6f6bc669b1159a7a82832eb17b0853a5fad822a7ecfc689f) (SHA-256: `e3d6b33265e3849e6f6bc669b1159a7a82832eb17b0853a5fad822a7ecfc689f`).

## Contributing

Contributions are welcome! Please read [CONTRIBUTING.md](CONTRIBUTING.md) for setup
instructions, project rules, and commit guidelines before opening a pull request.
