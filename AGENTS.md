# phonedesk — Agent instructions

PhoneDesk manages Microsoft Teams Phone configurations across two heads: an Avalonia desktop app and a stdio MCP server (`phonedesk-mcp`).

## Architecture

Clean Architecture under `src/`:
- `PhoneDesk.Domain` — framework-free rules, value objects, constants, contracts.
- `PhoneDesk.Application` — ports, use cases, and shared `Operations/` logic.
- `PhoneDesk.Infrastructure` — PowerShell/MSAL adapters (only layer with `System.Management.Automation` / `Microsoft.Identity.Client`).
- `PhoneDesk.Presentation` — Avalonia/MVVM UI (Domain + Application only; VM-first ViewLocator, no service locator).
- `phonedesk` (repo root exe) — desktop composition root (DI, `app.manifest`, version, `Modules`).
- `PhoneDesk.Mcp` (`src/PhoneDesk.Mcp`, exe `phonedesk-mcp`) — MCP server composition root (Domain + Application + Infrastructure only).

**Two heads, one logic**: put shared operation logic in `PhoneDesk.Application/Operations`; ViewModels and MCP tools only adapt it. Every feature/fix goes into both heads in the same change (or note why it's single-head in the PR). See `docs/mcp-server.md` and `.agents/skills/phonedesk-mcp/SKILL.md`. `DependencyRuleTests` enforces layer boundaries.

## Frozen / Do Not Touch

- **ScriptBuilders & auth**: `src/PhoneDesk.Infrastructure/ScriptBuilders/`, `MsalGraphAuthenticationService`, and `PowerShellContextService` — do not change behavior or emitted text without asking.
- **macOS signing cert**: "Teams Phone Manager Self-Signed" (`identifier "ch.realgar.teams-phonemanager" and certificate leaf = H"965282c9..."`, `~/.phonedesk-signing/signing.p12` and repo secrets). **Never regenerate** — preserves MSAL keychain / TCC grants across upgrades.
- **Pre-rebrand identifiers**: keep macOS bundle ID `ch.realgar.teams-phonemanager`, Inno `AppId` GUID, and dual release asset naming (`teams-phonemanager-win-x64-setup.exe` + both `SHA256SUMS` entries for legacy in-app updaters).

## Build, Test & Verification

- **Local test suite** (run before every PR — ordinary PRs only run Semgrep `review` on GitHub; the 4-platform `PR Validate` job runs only for Dependabot, `module-compatibility/*`, or manual `validate_ref`):
  ```powershell
  dotnet test PhoneDesk.slnx -c Release
  ```
- **Visual verification for UI changes**: render affected pages via `ScreenshotGenerator.cs` (`GENERATE_SCREENSHOTS=1`, outputs `docs/screenshots/` at 2560×1496) and inspect PNGs for overflow/clipping/alignment before opening a PR. `dotnet test` skips screenshot gen otherwise.
- **UI/Brand**: at 16px prefer simple outline FluentIcons glyphs; filled icons are fine on tinted badge circles/brand marks. Brand T-Pad monogram source is `assets/icon.svg` (regenerate via `assets/generate-icons.py`, gradient `#7B80EE → #45478F`).

## Release & CI

- **Workflow**: `.github/workflows/build.yml` (Windows Inno Setup, macOS x64/arm64 `.app`, Linux zip). PR checkouts use `github.event.pull_request.head.sha`.
- **release-please**: must stay on **v5** (SHA `45996ed1f6d02564a971a2fa1b5860e934307cf7`). Config: `release-please-config.json`, manifest: `.release-please-manifest.json`. Do **not** add `BREAKING CHANGE:` footers unless intending a major bump, and do **not** create tags manually.
- **Version sources**: `phonedesk.csproj` `<Version>`, `app.manifest`, `version.txt`, `src/PhoneDesk.Domain/ConstantsService.cs` (bump via `Scripts/bump-version.sh minor|patch|major`, or leave to release-please `feat:` commits).
- **macOS signing & Homebrew**: sign publish output **before** `.app` assembly (`Scripts/package-macos.sh`); never seal the bundle. Homebrew cask (`realgarit/homebrew-tap`) auto-bumps via `PAT_TOKEN` and uses `postflight_steps` `run` to strip `com.apple.quarantine`.
- **Dependency limits**: Avalonia 11 is the compatibility boundary (`docs/dependency-limits.md`); `FluentIcons.Avalonia` stays on `1.1.223`. When changing `src/PhoneDesk.Mcp` packages, keep `Microsoft.Extensions.Hosting` on 10.0.x and `Microsoft.Extensions.DependencyInjection` on the app's version (`scripts/publish-mcp-server.sh` fails if shared files differ).
- **PR workflow**: branch → run local tests → commit → push + PR → CI green → merge commit (not squash) → delete remote/local branches.

## Active Gotchas

- **Windows installer**: `installer/windows/phonedesk.iss` uses `CloseApplications=force` + WMI/Win32 process termination in `PrepareToInstall` because Restart Manager misses headless `phonedesk-mcp.exe`. Avoid `TProcessEntry32` fixed-array structs in Inno Pascal Script.
- **Bundled PowerShell module path**: both heads call `BundledModuleSearchPath.PrependToProcess()` so user-scope `Microsoft.Graph.Authentication` cannot auto-load before bundled `Modules`. Never use `Get-Command -Name ... -ListImported` for identity probes (still auto-loads).
- **Archived notes**: older session logs live in [`.agents/notes/working-notes-archive.md`](.agents/notes/working-notes-archive.md).
