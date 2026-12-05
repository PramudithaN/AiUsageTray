# Contributing to AI Usage Tray

Thank you for contributing to **AI Usage Tray**! Whether you are fixing a bug, adding a new AI provider, improving the UI, or helping with cross-platform support, please follow the guidelines below.

---

## Getting Started

### Prerequisites
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (`8.0.x`)
- Windows 10/11 (required to build and run the WPF desktop app)
- Git

### Setup & Local Testing
1. **Fork** the repository and clone your fork:
   ```powershell
   git clone https://github.com/<your-username>/AiUsageTray.git
   cd AiUsageTray
   ```
2. **Create a branch** from `main`:
   ```powershell
   git checkout -b feat/your-feature-name
   ```
3. **Build** the app:
   ```powershell
   dotnet build -c Release
   ```
4. **Run unit tests** (must pass on a clean machine without local IDE state):
   ```powershell
   dotnet run --project Tests\AiUsageTray.Tests.csproj
   ```
   *(Optional: if Antigravity is running locally, you can also test live quota fetching with `dotnet run --project Tests\AiUsageTray.Tests.csproj -- --live`.)*

---

## Project Rules

1. **No Administrator Privileges:** The app must always run as a standard user (`requestedExecutionLevel level="asInvoker"` in `app.manifest`). Do not introduce features that require UAC elevation.
2. **Privacy & Security First:**
   - Never commit API keys, OAuth tokens, browser cookies, `settings.json`, or local daemon files (`hub_*.json`).
   - Only read local credentials/logs needed for usage tracking, and never send local daemon tokens to remote servers.
3. **CI-Safe Tests:** All tests in `Tests/` must pass on clean GitHub Actions runners (`windows-latest`) where Antigravity, Claude, Codex, or Cursor are **not** installed locally.
4. **Focused Changes:** Keep pull requests scoped to a single feature or fix. Avoid unrelated formatting or refactoring changes.
5. **Preserve Existing Behavior:** Do not break single-file self-contained publishing (`dotnet publish`) or non-admin per-user execution.

---

## Commit Rules

We follow **Conventional Commits** so the git history and generated GitHub Release notes stay clean and readable.

### Format
```text
<type>(<scope>): <short imperative summary>
```
*(Scope is optional.)*

### Allowed Types
| Type | When to use |
|---|---|
| `feat` | A new feature or provider integration |
| `fix` | A bug fix |
| `docs` | Documentation changes (`README.md`, `CONTRIBUTING.md`, etc.) |
| `ui` / `style` | Visual/XAML/website styling changes without logic changes |
| `refactor` | Code restructuring without changing behavior |
| `test` | Adding or updating tests |
| `ci` | GitHub Actions workflows or build scripts |
| `chore` | Dependency updates, metadata, or maintenance tasks |

### Commit Guidelines
- Use the **imperative mood** in the subject line: `"Add Claude quota reset timer"`, not `"Added..."` or `"Adding..."`.
- Keep the subject line **under 72 characters** and do not end it with a period.
- Keep each commit focused on **one logical change**; do not commit broken/WIP code to PRs.
- Examples:
  - `feat(providers): add DeepSeek usage provider`
  - `fix(flyout): prevent overflow tray focus-steal from hiding window`
  - `docs: add contributing and commit guidelines`
  - `ci(release): enable single-file compression for Windows builds`

---

## Pull Request Process

1. Ensure `dotnet build -c Release` succeeds with **0 errors**.
2. Ensure `dotnet run --project Tests\AiUsageTray.Tests.csproj` passes.
3. Reference any related issue in your PR description (e.g., `Closes #1`).
4. Include screenshots or GIFs for any UI or tray icon changes.
5. Open a PR against `main` and respond to review feedback.
