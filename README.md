# AiUsageTray

![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
![WPF](https://img.shields.io/badge/WPF-Windows_10%2F11-0078D4?style=for-the-badge&logo=windows&logoColor=white)
![C#](https://img.shields.io/badge/C%23-12-239120?style=for-the-badge&logo=csharp&logoColor=white)

> A lightweight Windows 10/11 system tray widget that monitors AI coding tool quotas and usage across Claude, GitHub Copilot, Cursor, Codex/ChatGPT, and Gemini/Antigravity.

---

## 📖 About This Project

`AiUsageTray` runs silently in the Windows notification area with a dynamic circular progress ring icon reflecting your highest-used AI quota. Clicking the tray icon opens a native-styled flyout summarizing all 5 providers, reset countdowns, and usage details, with optional Windows toast notifications at 80% and 95% thresholds.

---

## ✨ Features

- 🎯 **Dynamic Tray Ring** - Circular progress ring in the system tray showing your most-constrained provider, color-coded green/amber/red.
- 📊 **5 AI Tool Integrations** - Tracks Claude Code & Pro/Max, GitHub Copilot, Cursor, OpenAI Codex CLI / ChatGPT, and Gemini CLI / Antigravity.
- 🔍 **Auto-Discovery + Cookies** - Reads local CLI logs, IDE SQLite databases (`state.vscdb`), `gh` CLI tokens, and Chromium browser cookies (DPAPI + AES-GCM).
- ⚡ **Live Local Log Watching** - `FileSystemWatcher` triggers near-instant refreshes when local Claude or Codex session logs update.
- 🔔 **Quota Toast Alerts** - Sends deduplicated Windows 10/11 toast notifications at 80% and 95% usage per reset window.
- 🚀 **Run at Startup** - Optional Windows startup registry toggle and manual PAT/API key fallbacks in Settings.

---

## 🛠️ Tech Stack

| Layer | Technology |
|-------|-----------|
| Framework | [.NET 8 WPF](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/) (`net8.0-windows10.0.19041.0`) |
| Tray Integration | [H.NotifyIcon.Wpf](https://github.com/HavenDV/H.NotifyIcon) (`2.1.3`) |
| UI Components | [WPF-UI](https://wpfui.lepo.co/) (`3.0.5`) |
| Local Storage | [Microsoft.Data.Sqlite](https://www.nuget.org/packages/Microsoft.Data.Sqlite) (`8.0.11`) |
| Notifications | [Microsoft.Toolkit.Uwp.Notifications](https://www.nuget.org/packages/Microsoft.Toolkit.Uwp.Notifications) (`7.1.3`) |

---

## 📋 Prerequisites

- [Windows 10 (19041+) or Windows 11](https://www.microsoft.com/windows)
- [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

---

## ⚙️ Getting Started

### 1. Build the project

```powershell
cd D:\Projects\AiUsageTray
dotnet restore
dotnet build -c Release
```

### 2. Run the widget

```powershell
dotnet run
```

### 3. Publish as a single `.exe`

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

---

## 📁 Project Structure

```text
AiUsageTray/
├── Models/                    # ProviderUsage and AppSettings persistence models
├── Services/                  # TrayIconRenderer, PollingCoordinator, BrowserCookieReader, StartupService
│   └── Providers/             # IUsageProvider implementations for Claude, Copilot, Cursor, Codex, Gemini
├── ViewModels/                # FlyoutViewModel observable state
├── Views/                     # UsageFlyoutWindow and SettingsWindow XAML + code-behind
├── App.xaml / App.xaml.cs     # Single-instance host, tray icon wiring, and lifecycle
├── app.manifest               # PerMonitorV2 DPI awareness manifest
└── AiUsageTray.csproj         # Project file and NuGet dependencies
```
