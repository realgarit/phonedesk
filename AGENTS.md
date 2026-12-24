# phonedesk — Agent instructions

> Canonical instructions for all coding agents (Claude Code, Codex, GitHub Copilot). Codex reads this directly; Claude and GitHub Copilot use pointer files when present.

## Architecture (Clean Architecture)

4 layers under `src/`:
- `PhoneDesk.Domain` — framework-free (rules, value objects, constants, holiday computus, `LogLevel`, `IPhoneManagerVariables`/`IHolidayEntry`/`IDaySchedule` contracts)
- `PhoneDesk.Application` — ports (interfaces) + use cases (`ValidationService`)
- `PhoneDesk.Infrastructure` — PowerShell/MSAL adapters (only layer with `System.Management.Automation` and `Microsoft.Identity.Client`)
- `PhoneDesk.Presentation` — Avalonia/MVVM UI (depends only on Domain + Application)
- `phonedesk` (repo root exe) — composition root (DI, app.manifest, version, Modules content)
- `PhoneDesk.Mcp` (`src/PhoneDesk.Mcp`, exe `phonedesk-mcp`) — second composition root: a stdio MCP server for AI clients. Depends on Domain + Application + Infrastructure only, never Presentation or a UI framework.

**Two heads, one logic**: operation logic both heads need (command runner with audit, Guided Setup step scripts, snapshot, health check, output parsing, bulk script) lives in `PhoneDesk.Application/Operations`. ViewModels and MCP tools only adapt it. See `docs/mcp-server.md` and the `phonedesk-mcp` skill in `.agents/skills/`.

**Dependency Rule**: enforced by `DependencyRuleTests` — forbidden inward deps fail the build.
**ObservableObject models** = Presentation concern. **VM-first ViewLocator** (no service locator).

## Frozen / Do Not Touch

### Graph/PowerShell script builders & auth
The `ScriptBuilders` in `src/PhoneDesk.Infrastructure/ScriptBuilders/` and the auth flow (`MsalGraphAuthenticationService`, `PowerShellContextService`) are **off-limits** — do NOT change behavior or emitted text without asking. Structural changes (relocating, interfaces) OK if output stays byte-identical.

### macOS signing cert
The self-signed cert "Teams Phone Manager Self-Signed" (stable designated requirement `identifier "ch.realgar.teams-phonemanager" and certificate leaf = H"965282c9..."`) keeps MSAL keychain items / TCC grants across upgrades. **NEVER regenerate** — p12 at `~/.phonedesk-signing/signing.p12`, also in repo secrets.

## UI / Icons

At 16px, dense FluentIcons glyphs (e.g. `PeopleTeam`, 3 figures) look thicker than sparse outlines. **Prefer simple outline glyphs** (1-2 subjects) for nav/buttons. Filled icons are OK on tinted badge circles (`.icon-badge` style), empty states, brand marks — solid glyphs can't have stroke-weight mismatches.

**Brand**: T-Pad monogram (dial-pad dots, "T" at full white, side dots 38% opacity, diagonal gradient **#7B80EE → #45478F** + top sheen). Canonical source `assets/icon.svg`; all derived icons regenerate via `assets/generate-icons.py`; `BrandGradientBrush` in App.axaml.

README screenshots at `docs/screenshots/` (2560×1496 = 1280×720 @2x + synthetic macOS title bar) regenerate via `ScreenshotGenerator.cs` (xunit `[Fact]`, only runs with `GENERATE_SCREENSHOTS=1`, uses Avalonia.Headless + real Skia, stubs services, validates frames before overwriting).

## Release Workflow

- **Release-please-action**: Must use **v5** (SHA: `45996ed1f6d02564a971a2fa1b5860e934307cf7`), NOT v4. v4 is deprecated (Node 20) and causes issues.
- **Config file**: `release-please-config.json`
- **Manifest file**: `.release-please-manifest.json`
- **Workflow file**: `.github/workflows/build.yml`
- **Version source**: `phonedesk.csproj` `<Version>` — also in `app.manifest` and `ConstantsService.cs`. Bump via `Scripts/bump-version.sh minor|patch|major`.

### Phantom v4.0.0 PR — root fix & prevention

Release-please repeatedly created v4.0.0 PRs because old squashed commit `0406e3d` contained `BREAKING CHANGE: ViewModel constructors now require ISharedStateService and IDialogService parameters`.

**Recovery boundary**: `last-release-sha` is a temporary recovery override, not a permanent anchor. Release 3.29.4 removes the override after recovering from old Release-As footers. Normal release discovery must follow the latest published release so old commits cannot generate phantom releases.

**Do NOT reintroduce `BREAKING CHANGE:` footers unless you actually intend a major bump.**

### macOS signing & Homebrew delivery

- Sign publish output BEFORE .app assembly (`Scripts/package-macos.sh`); bundle is never sealed (codesign rejects .NET managed-dll layout as nested code).
- Homebrew cask (`realgarit/homebrew-tap`) needs a `postflight_steps` `run` step (the `postflight` Ruby block is deprecated) stripping `com.apple.quarantine` — Homebrew quarantines cask downloads and Gatekeeper SIGKILLs (exit 137) quarantined ad-hoc/self-signed binaries.
- `bump-homebrew-cask` job pushes via `PAT_TOKEN`.

## CI

- Build runs on Windows, macOS (x64 + arm64), Linux
- **Pull requests**: the four-platform `PR Validate` job runs only for Dependabot PRs and the bundled-module update PR (`module-compatibility/*`); it can be started by hand with `validate_ref`. Every other PR, the release PR included, is tested locally before it is opened (`dotnet test PhoneDesk.slnx -c Release`, both test projects); its only check on GitHub is the Semgrep scan (`review`). The release PR can be merged as soon as its Semgrep check is green. Local tests run on Windows only, so a Linux- or macOS-only break shows first in the release build after the merge: it tests all four platforms before it packages, and a failed release is recovered with the `release_tag` input after the fix.
- **Unit tests**: keep tests that protect behaviour (validation, generated scripts, view-model flows, portability, holidays, localization, release configuration). Do not add tests that only show a mock passes a value through, that a getter returns what was set, or that repeat an existing case.
- Windows: Inno Setup installer; macOS: ad-hoc signed .app bundle; Linux: zip
- **PR checkout**: `github.event.pull_request.head.sha` (not merge ref) to avoid race where merge ref is deleted before runner picks up the job
- `dotnet test` skips screenshot gen unless `GENERATE_SCREENSHOTS=1`

## Workflow Convention (PR workflow)

Always: **branch → run the full test suite locally → commit → push + open PR → CI green → merge (merge commit, not squash) → clean up ALL branches** (remote delete, local branches, stale worktrees). Always end a working session with a version bump (the bump IS the release trigger). Do NOT create tags manually — build.yml auto-creates them.

## Project memory (distilled)

<!-- Curated snapshot of prior agent session knowledge (2026-07-17). Claude's private memory remains canonical; update via Working notes. -->

- **Visual verification required for UI changes**: never merge new/changed pages, dialogs, or panels on unit tests alone. Render every new/affected page in its key states (empty, populated, long text, filters open) via the headless harness (`ScreenshotGenerator.cs` pattern, `GENERATE_SCREENSHOTS=1`), then actually inspect the resulting PNGs for overflow, clipping, alignment, and centering before opening the PR. This was learned the hard way — UI shipped with unit tests only has twice gone out with text overflow / mis-centered layouts (History page, Dashboard, dry-run preview).
- Icon and screenshot/brand conventions, the Clean Architecture layering, the frozen Graph/PowerShell + auth surface, the macOS signing/delivery pipeline, and the branch→PR→CI→merge→cleanup workflow are covered above under their own sections — treat those as the durable ground truth alongside this one.
- Homebrew cask auto-bump (`PAT_TOKEN` → `realgarit/homebrew-tap`) has tap write access and is confirmed working end-to-end; no manual cask bumps needed.

## Two heads

Every feature and every fix goes into both heads in the same change: the desktop app (GUI) and the MCP server. Put the logic in `PhoneDesk.Application/Operations` and let a ViewModel and an MCP tool adapt it. A change that only one head can have (a control, a tool description) says so in its PR.

<!-- agent-hybridization: v2 -->
## Cross-agent conventions

- This file (`AGENTS.md`) is the single source of truth for always-on agent instructions in this repo (AAIF open standard). Tool-specific pointer files (`CLAUDE.md`, `.github/copilot-instructions.md`, `GEMINI.md` if present) are pointers only — never duplicate content into them. Keep this file focused on **non-discoverable** facts and well under 24 KB (Antigravity per-file budget) / 32 KiB (Codex default cap).
- Shared repository skills live in `.agents/skills/` (one folder per skill with a `SKILL.md` per the `agentskills.io` open standard). Codex, GitHub Copilot, Cursor, Google Antigravity, and Gemini CLI scan `.agents/skills/`. Claude Code scans `.claude/skills/` natively — keep any `.claude/skills/` compatibility bridge pointer-only or generated from `.agents/skills/`; never maintain two independent sources. New shared skills always go in `.agents/skills/`.
- Path-scoped rules (e.g., `.claude/rules/`, `.agents/rules/`, `.github/instructions/`, `.cursor/rules/`) stay scoped to their file globs rather than being flattened into root `AGENTS.md`.
- Local/personal overrides (`AGENTS.override.md`, `CLAUDE.local.md`, `.claude/settings.local.json`) belong outside shared instructions.
- MCP server configs vary by tool (`.mcp.json`, `.cursor/mcp.json`, `.github/mcp.json`/`.vscode/mcp.json`, `.codex/config.toml`, `.gemini/settings.json`). Keep server definitions aligned when modifying them.
- Session continuity across tools: before ending substantial work in ANY tool, record durable context (decisions, gotchas, resumable state) in "Working notes" below or fold it into the relevant section above.

## Working notes

<!-- Any agent: keep at most 5–10 short dated bullets (YYYY-MM-DD — note). Prune stale notes, fold durable rules into sections above, or spill longer logs to .agents/notes/ or docs/ so AGENTS.md stays lean. -->

- Earlier working notes archived in [`.agents/notes/working-notes-archive.md`](.agents/notes/working-notes-archive.md).
- 2026-12-21 — **Migration feedback, change B (group members, caller ID)**: `GroupMembers` (Graph: `Get-MgGroupMember`, `New-MgGroupMember`, `Remove-MgGroupMemberDirectoryObjectByRef`; refuses dynamic/synced/mail-enabled non-unified/role-assignable groups; one step per member, "already exist" counts as done) behind MCP `list_group_members`/`change_group_members` and the Members dialog of M365 Groups. `CallerIdPolicies` reads `Get-CsCallingLineIdentity` with each resource account (`Get-CsOnlineUser`), `Get-CsGroupPolicyAssignment -PolicyType CallingLineIdentity` (rank read from `Rank`, else `Priority`) and for a user `Get-CsUserPolicyAssignment` (`PolicySource` Direct/Group; empty = Global); assigns with `Grant-CsCallingLineIdentity -Identity` (`$null` removes) or, for a group, `Remove-CsGroupPolicyAssignment` + `New-CsGroupPolicyAssignment -Rank` (no Set exported; when the add fails the script re-adds the old policy/rank and reports `RESTORED`/`RESTORE FAILED`). `Grant-CsCallingLineIdentity -Group -Rank` (the GrantToGroup set) might update in place but is untested against a tenant. Graph user lookup by sign-in name uses `-Filter "userPrincipalName eq …"` (the SDK does not encode `#EXT#` in `-UserId`). Edit targets: `PhoneTarget.LooksLikeNumber` is only `+`/`tel:` or digits with separators, never a GUID or UPN that starts with a digit. A queue prompt lock (audio / unknown kind) holds only for the current kind: `Assess` defers it to `AssessExit`, and the desktop row follows `ObjectEdit.PromptFor` and sends only edited fields (`EditFieldRow.Baseline`), like MCP. Voice-app target types include `ApplicationInstance` (queue) and `OrganizationalAutoAttendant`/`HuntGroup` (AA health). Policy create/update is out of scope (Teams admin center). MCP `list_caller_id_policies`, `caller_id_effective_policy` (read-only server too) and `assign_caller_id_policy`; desktop page **Caller ID** (`CallOutbound` icon, Tools group). Group kinds, skips and findings carry codes so the desktop localizes them.
- 2026-12-21 — **Migration feedback, change A (external targets, queue announcements, on-call health note)**: `ObjectEdit` takes an external number as target (`PhoneTarget.Normalize` → `tel:+E164`; queue `Forward` only, attendant `ExternalPstn` entity) and two queue fields `overflowPrompt`/`timeoutPrompt`. Teams keeps one announcement per exit, action and target kind (`Overflow<Kind>TextToSpeechPrompt`, kinds in `ObjectEdit.PromptKinds`); the read puts all of them and the target `Type` into `Scope` (bound by `ApprovedState`), a kind change makes the prompt an explicit change compared with the new kind's stored text, and the exit step is built by splatting so a prompt is sent only when it is a listed change (an audio prompt is never cleared). Warnings carry codes (`EditWarning`) so the desktop localizes them. Health: `HEALTH_AA` row has a third field (default routing incl. transfer target kind; parser accepts 2 or 3 fields); a 24/7 transfer to a person/number is an Information note `…:around-the-clock:<id>`, to a voice app stays the `missing` warning; `TenantHealthRuleCatalog.SuppressionIds/IsSuppressed` keeps old `missing` suppressions valid in both heads. Version: left to release-please (`feat:` commits); the bump script would collide with its release PRs.
- 2026-12-14 — **Windows installer locked-DLL upgrade fix (#339)**: Upgrading over a running headless `phonedesk-mcp.exe` (or a slowly exiting `phonedesk.exe`) failed with `DeleteFile failed; code 5` because Inno Setup's `CloseApplications=yes` relies on Restart Manager, which cannot close headless console processes. `installer/windows/phonedesk.iss` now sets `CloseApplications=force` and implements `PrepareToInstall` using WMI (`Win32_Process` filtered to `{app}`) plus Win32 `OpenProcess` / `TerminateProcess` / `WaitForSingleObject` (with `taskkill` fallback if WMI is unavailable) to wait up to 3s for graceful GUI shutdown and then stop/wait on any remaining processes inside `{app}`. `GitHubUpdateInstallerService` also passes `/FORCECLOSEAPPLICATIONS`, and `scripts/smoke-test-windows-installer.ps1` runs in `Package smoke (Windows installer)` to verify an in-place silent upgrade over a live locking `phonedesk-mcp.exe` (and checks the Inno Setup log for zero `DeleteFile failed` entries). Note: avoid `TProcessEntry32` fixed-array structs in Inno Setup Pascal Script (RemObjects Pascal Script struct marshaling breaks `Process32FirstW`).
- 2026-12-14 — **Graph assembly conflict & WinHttpHandler NU1902**: Calling `switch_profile` (or `TenantIdentity.GetReadCommand()`) before `check_modules` auto-loaded a user-scope `Microsoft.Graph.Authentication` before the bundled `Modules` folder was on `PSModulePath`, making `connect_graph` fail with `Assembly with same name is already loaded`. In addition, launching outside `pwsh` lets PowerShell 7's first runspace prepend `Documents\PowerShell\Modules` ahead of `PSModulePath`. Both heads now call `BundledModuleSearchPath.PrependToProcess()` at startup and after `PowerShellContextService` opens its initial runspace (placing default PS7 module dirs after the bundle), and `TenantIdentity.GetReadCommand()` guards `Get-CsTenant`/`Get-MgContext` with `Get-Module`/`Test-Path Function:` plus `AppDomain` assembly lookup (never `Get-Command -Name ... -ListImported`, which still auto-loads). Also bumped `Microsoft.PowerShell.SDK` and `System.Management.Automation` `7.6.10` → `7.6.11` to pick up `System.Net.Http.WinHttpHandler` `10.0.16` (GHSA-8965-ccpx-x224 / `NU1902`). Frozen `ScriptBuilders` and `PowerShellContextService` remain untouched. Local Release suite: 873 unit + 534 integration passed.
- 2026-12-10: CI is hosting only (owner's decision for all his repositories). Nothing changed in `build.yml`: ordinary pull requests only get the Semgrep scan. Run the checks on your machine before a PR. CI will not catch a failing test. Dependabot merges every minor and patch update by itself now; major updates wait for a person.
- 2026-10-12 - Operator accepted Avalonia 11 as the compatibility boundary for #203. Explicit NuGet upper bounds and Dependabot exclusions enforce it; docs/dependency-limits.md records the verified failures and the conditions for a future migration.
- 2026-10-12 - Release 3.29.3 includes the compatible dependency wave from #201. Keep the release-please manifest aligned with version.txt, composition-root version, Windows manifest and displayed ConstantsService version. Dependency validation passed 691 local tests and all four platform PR jobs.
- 2026-10-12 - Aligned all Avalonia 11 packages to 11.3.22 for the dependency wave. FluentIcons.Avalonia remains at the compatible 1.1.223: the proposed 1.3.316 targets pre-0.11 Avalonia, while 2.1.344 requires Avalonia 12. Local Release tests: 662 unit and 29 integration passed. Avalonia 12 requires a separate migration.
- 2026-10-08: Dependabot alerts/security updates are enabled. Version updates run
  weekly on Monday at 06:00 Europe/Zurich for the manifests in .github/dependabot.yml.
  Minor/patch updates are grouped, majors stay separate, and merging remains review-driven.
  Routine versions have a seven-day cooldown; security updates are not delayed.
- 2026-07-21 — **Rebranded to PhoneDesk** (Store name "PhoneDesk") after MS Store cert failure 10.1.1.1 (name led with "Teams" trademark). Repo is now `realgarit/phonedesk` (git/release URLs redirect; GitHub Pages URLs did NOT — Store package URL updated). FROZEN despite rebrand: macOS bundle id `ch.realgar.teams-phonemanager`, signing identity `Teams Phone Manager Self-Signed` (cert CN), Inno `AppId` GUID, ScriptBuilders output. **Legacy updater bridge**: pre-rebrand in-app updaters only accept a release asset named exactly `teams-phonemanager-win-x64-setup.exe` — CI attaches the installer under both names + both SHA256SUMS entries; keep until old installs are negligible.
