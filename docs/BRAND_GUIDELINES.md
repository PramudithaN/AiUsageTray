# AI-USAGE (AiUsageTray) - Brand Guidelines

This document defines the visual identity, logo system, color palette, typography, and application iconography standards for **AI-USAGE** (`AiUsageTray`).

---

## 1. Brand Overview

**AI-USAGE** (`AiUsageTray`) is a lightweight Windows system tray utility for monitoring live AI coding tool quotas and reset windows at a glance. The visual identity pairs a sharp, forward-pointing geometric wedge mark with high-contrast condensed uppercase typography.

---

## 2. Logo System

### 2.1 Primary Logo Lockup (With Wordmark)

The primary logo combines the **3-slice geometric wedge mark** on the left with the **`AI-USAGE`** wordmark on the right.

| Variant | Usage | Asset |
|---|---|---|
| **Light Background** | Documentation, light surfaces, print, GitHub light theme | [`Assets/logo.png`](../Assets/logo.png) |
| **Dark Background** | Dark UI surfaces, GitHub dark theme | [`Assets/logo-dark.png`](../Assets/logo-dark.png) |

<p align="center">
  <img src="../Assets/logo.png" alt="AI-USAGE Primary Logo (Light)" width="340" />
</p>

### 2.2 Icon Mark (Without Text)

The standalone icon mark is used wherever space is constrained or text is redundant, most notably as the **Windows `.exe` application icon**, window titlebar/taskbar icon, flyout header mark, and About card badge.

<p align="center">
  <img src="../Assets/app-icon.png" alt="AI-USAGE Icon Mark" width="128" />
</p>

- **Master PNG**: [`Assets/app-icon.png`](../Assets/app-icon.png) (`512x512` transparent RGBA)
- **Windows Executable Icon**: [`Assets/app-icon.ico`](../Assets/app-icon.ico) (multi-resolution: `16x16`, `24x24`, `32x32`, `48x48`, `64x64`, `128x128`, `256x256`)

### 2.3 Clear Space & Minimum Size

- **Clear space**: Maintain a minimum clear space equal to the height of the smallest wedge gap (`~0.25x` icon height) on all four sides of the mark or lockup.
- **Minimum digital size**:
  - Primary lockup: `160px` width minimum (below this, switch to the standalone icon mark).
  - Icon mark: `16x16` px minimum (using the multi-resolution `.ico` for crisp small-size rendering).

### 2.4 Usage Do's and Don'ts

- **Do** use `Assets/app-icon.ico` / `Assets/app-icon.png` (without text) for the `.exe` icon, window icons, and compact UI chrome.
- **Do** use `Assets/logo-dark.png` on dark backgrounds (`#0B0C0F`, `#10141C`, GitHub dark mode) and `Assets/logo.png` on light backgrounds.
- **Don't** stretch, skew, rotate, or alter the angle of the three wedge slices.
- **Don't** recolor the red-to-black gradient of the icon mark or place the dark-text lockup directly on a dark background.
- **Don't** use the full lockup with text inside the `.exe` icon or at `16x16` to `32x32` px sizes.

---

## 3. Color Palette

### 3.1 Brand Mark Gradient

The icon mark uses a directional red-to-obsidian gradient from upper-right/upper-left down to the bottom-left corner:

| Role | Hex | Usage |
|---|---|---|
| **Crimson Peak** | `#BA0000` | Upper highlight of the wedge mark |
| **Brand Red** | `#950000` | Mid-upper body of the wedge mark |
| **Deep Carmine** | `#460000` | Lower-mid transition |
| **Obsidian Black** | `#090000` | Base shadow of the wedge & light-mode wordmark |
| **Snow White** | `#F8FAFC` | Dark-mode wordmark & primary light text |

### 3.2 Application UI & Status Colors

The Windows desktop UI pairs dark translucent surfaces with semantic quota-status colors:

| Role | Hex | Usage |
|---|---|---|
| **Flyout Surface** | `#FA0B0C0F` | Primary flyout card background |
| **Hairline Border** | `#26FFFFFF` / `#14FFFFFF` | Card borders and section dividers |
| **Healthy / Accent** | `#6CB6FF` | Default progress bar & active accent |
| **Warning State** | `#F59E0B` | Quota usage >= 70% |
| **Critical / Error** | `#FF5A4E` / `#EF4444` | Quota usage >= 90% or error state |

---

## 4. Typography

### 4.1 Primary Brand Typeface: **Bebas Neue**

All brand display typography and wordmark treatments use **Bebas Neue** (all-caps condensed sans-serif) across its five official weights/styles:

| Style | Weight Role | Usage |
|---|---|---|
| **Bebas Neue Thin** | Ultra-light display | Wordmark prefix (`AI-US`), subtle large numerals, minimalist headers |
| **Bebas Neue Light** | Light display | Secondary display labels, sub-headings, metadata callouts |
| **Bebas Neue Book** | Balanced display | Mid-weight section titles and navigation labels |
| **Bebas Neue Regular** | Standard display | Primary headings, card titles, release banners |
| **Bebas Neue Bold** | Heavy emphasis | Wordmark suffix (`AGE`), hero titles, key callouts |

#### Wordmark Weight Pairing

The **`AI-USAGE`** wordmark is constructed using deliberate weight contrast within the Bebas Neue family:
- **`AI-US`** -> **Bebas Neue Thin** (or **Light** at small sizes for legibility)
- **`AGE`** -> **Bebas Neue Bold** (or **Regular** when paired with Light)

This contrast visually separates *"AI-US"* from *"AGE"* without needing a second color or font family.

### 4.2 UI Body Typeface

Inside the Windows desktop application (flyout rows, settings controls, tooltips, and taskbar pill), pair Bebas Neue display headers with **`Segoe UI`** (Windows system UI font) for maximum legibility at `11.5px` to `15px`.

---

## 5. Application & Build Iconography

### 5.1 Executable & Window Icon

- **`.csproj` `<ApplicationIcon>`**: Configured to `Assets\app-icon.ico` in [`AiUsageTray.csproj`](../AiUsageTray.csproj) so that `AiUsageTray.exe` embeds the standalone icon mark (without text) in Windows Explorer, shortcuts, and the taskbar.
- **WPF Window Icon**: `SettingsWindow` references `pack://application:,,,/Assets/app-icon.ico` for its window/taskbar icon, and `AboutPage` + `UsageFlyoutWindow` display `pack://application:,,,/Assets/app-icon.png`.

### 5.2 System Tray Icon

- At runtime, the system tray icon is dynamically rendered by [`Services/TrayIconRenderer.cs`](../Services/TrayIconRenderer.cs) to show the highest-priority active AI provider's icon and live quota progress bar/ring.

---

## 6. Repository Asset Inventory

| File | Purpose | Format |
|---|---|---|
| [`Assets/app-icon.ico`](../Assets/app-icon.ico) | Windows `.exe` & window icon (no text) | Multi-res `.ico` (`16` to `256` px) |
| [`Assets/app-icon.png`](../Assets/app-icon.png) | Standalone icon mark for UI & docs (no text) | `512x512` RGBA PNG |
| [`Assets/logo.png`](../Assets/logo.png) | Full lockup with `AI-USAGE` wordmark (light bg) | Transparent RGBA PNG |
| [`Assets/logo-dark.png`](../Assets/logo-dark.png) | Full lockup with `AI-USAGE` wordmark (dark bg) | Transparent RGBA PNG |
