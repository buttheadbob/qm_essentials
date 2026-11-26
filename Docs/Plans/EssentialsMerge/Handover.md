# Handover and Session Log

## 1. Current state

| Item | Value |
|---|---|
| Date | 2026-11-24 |
| Destination repository | `C:\Development\Development\Public\qm_essentials` |
| Branch | `merge/sensessentials` (local only) |
| Base commit | `f282ae8` (`main`: Essentials 1.1.3) |
| Plan commits | `f3f5d68` (initial plan), `3a6f62d` (scheduler test result) |
| Current HEAD | See `git log --oneline`; the Quasar 1.7 browser migration starts at `3793c04`, with deep-review fixes through `157b354`. The Python rig cleanup, the Quasar UX rewrite and the test-identity build switches are uncommitted in the working tree. |
| Code changes | Command namespace migration; MOTD/backpacks/suit refill/stop ships; homes cooldown/combat/rank limits/admin commands, backup/restore and Quasar central sync; ship fixer transfer/safe spawn; command permissions; legacy config import; Discord log relay; StepDirector scheduler synthesis with runtimes, async shell waits, votes and snapshots; block/cleanup presets; feature folders; Quasar 1.7 worker adapter plus separate WebAssembly browser assembly |
| Build/test status | **The solution builds on this machine** (`dotnet build Essentials.sln -c Debug`). Unit tests: **115/115 pass on net10 and 87/87 on net48**, including the browser contract, operation registration, uploads, profile failure handling, homes merge, the test manifest, the Discord interaction prefix and multi-day scheduled flags. The preserved Sens Essentials scheduler tests pass **42/42 on net48 and net10**. The command scanner reports **196 commands**. `ruff check tests setup.py` is clean after fixing 48 Python rig findings. Linux Docker checks: server Release build **0 warnings/0 errors**, Quasar build **0 errors**, net10 tests **107/107**, Python collection **533** with the moved `rock` fixture resolving, Quasar 1.7 container health and plugin discovery. The Quasar UX rewrite and test-identity build pass with **0 warnings/0 errors**; C# tests are **115/87**. The 8091 test instance serves `/essentials-test` while `/essentials` is 404, and the nav item is in the top **Control plane** group. The prepared test server is running with the **Essentials Test** dev folder; `state.read` returned `plugin: EssentialsTest`, `enabled: true`, `worldLoaded: true`. The structured list editors, multi-day flags, config section navigation, hero corners and host sidebar were checked in headless Chrome; a signed-in manual UI pass remains. Config apply now replaces list options instead of appending, so removing rows and applying clears them; cleanup presets, permission rules and a Tuesday/Wednesday auto command were verified with add/apply/remove round-trips. No full live game rig yet. |
| Remote operations | **None. Do not push, merge to remote, or update upstream.** |

Sens Essentials source preserved locally:

| Item | Value |
|---|---|
| Worktree | `C:\Development\Development\Public\SensEssentials\.claude\worktrees\cancel-reentrancy` |
| Branch | `fix/cancel-reentrancy` |
| WIP commit | `496c7dd` — “WIP: preserve cancel-reentrancy scheduler refactor and tests before Essentials merge” |
| Contents | `StepDirector`, `WorldSession`, `LocalClock`, rewritten `AutoCommand`, `AutoCommandTests` (42 cases), preset runner, Quasar UI changes |
| Test status | **42/42 pass on net48 and net10** (`dotnet test Tests/SensEssentials.Tests/SensEssentials.Tests.csproj -c Release`). The full plugin has not been built. |

The WIP commit is a preservation commit, not a finished branch. It must be reviewed, built and tested before code is copied.

---

## 2. Locked decisions

- Merge into `qm_essentials`; remove Sens Essentials after parity.
- No Torch.
- `!ess <player command>` and `!ess admin <admin command>` only. No aliases, no legacy roots, no short forms.
- Admin = Moderator, SpaceMaster, Admin or Owner.
- Shared config model + `MagnetarConfig` wrapper.
- One file per feature by default; partial classes allowed for large features in the same feature folder.
- Features grouped under `Features/Administration`, `Automation`, `Grids`, `World`, `Core`, and `Cluster` later.
- Homes is player quick travel; finish cooldown, optional combat block, rank limits, admin commands and Quasar central sync.
- Ship fixer base preserves ownership/PCU; `!ess fixship transfer` is the opt-in transfer command with PCU/block limits. Voxels/station always exact; moving ships safe search unless `AlwaysRespawnInPlace`; eject pilots always.
- No webhooks. Discord is Quasar-bot only.
- Discord log handler settings live in the Essentials config (Option A); Quasar profiles select per-server/per-group configs.
- Permissions support player, game role and Discord role rules.
- Command permissions enabled now; default master switch off until rules are configured.
- Review skills only; no gate/lease/nonce machinery.
- Release only when server, UI, Discord, tests and docs are complete.
- Cluster after the UI; alpha/Linux-only; not v2.0 acceptance.

---

## 3. What was done

- Read both repositories, their docs, tests, config files and the Magnetar `PluginSdk`.
- Found and preserved the Sens Essentials `cancel-reentrancy` worktree.
- Ran the preserved scheduler tests: **42/42 pass on net48 and net10**.
- Created the local merge branch `merge/sensessentials` in `qm_essentials`.
- Applied the command namespace migration:
  - 125 commands moved under `!ess admin`;
  - `fixshipmod` -> `!ess admin fixship`, `fixshipmodid` -> `!ess admin fixship id`;
  - `!stone` -> `!ess stone`;
  - removed the `fixship`, `fixshipmod`, `fixshipmodid`, `reload` and `stone` command roots;
  - added `!ess admin` and `!ess admin help` overview;
  - added `!ess admin homes list|delete|clear`;
  - command scanner passes the admin-path rule with 181 commands.
- Added `ServerPlugin/Features/Motd.cs`, `Backpacks.cs` and `SuitRefill.cs`; wired session events, stop-ships-on-start, and `!ess admin refill`.
- Added homes cooldown, optional enemy-proximity combat block, per-rank limits and admin homes commands.
- Added ship fixer transfer commands and config: base fixship preserves ownership; `!ess fixship transfer`; `!ess admin fixship transfer|forcetransfer`; PCU/block limit check on transfer.
- Added `Features/Administration/Permissions.cs`: player, game-role and Discord-role rules, a Harmony guard on `CommandDispatcher.Handle`, and `!ess admin permissions` commands. Console and Owners always pass, so a bad rule cannot lock the owner out.
- Added `Features/Administration/ConfigImport.cs`: first-run import from Sens Essentials Magnetar/Torch and qm configs, `!ess admin importconfig check|apply`, `!ess admin configcheck`, atomic save and verify, archive/delete.
- Moved all data to `UserData/Essentials/` through `Features/Core/PluginPaths.cs`.
- Added `Features/Administration/DiscordLogRelay.cs`: filters plugin log entries per configured handler and buffers them for the Quasar bot. No webhooks.
- Added `ServerPlugin/Plugin.Quasar.cs`: a duck-typed companion handler (`QuasarCompanionPluginId` + `HandleQuasarCompanionRequestAsync`) with status, config schema/get/apply/check, command.run, permissions check (game and Discord roles), homes list/delete/clear/export/import, log drain/clear and import operations.
- Added the Quasar UI plugin under `QuasarPlugin/Essentials.Quasar/`: a native Razor page (no MudBlazor), schema-driven config editor, homes admin, log drain/post, migration and command console; `/essentials` Discord command with autocomplete, role rules and confirmation buttons; a background log relay; `quasar-plugin.json`.
- Split the Quasar UI for 1.7's WebAssembly dashboard: `Contracts/EssentialsQuasarUi.cs` holds the DTOs and operation names, `Essentials.Quasar.Browser` holds the Razor page and SDK client, and `Essentials.Quasar` is now the worker adapter. The worker registers 21 authorized browser SDK operations; config apply, profile save and log posting use uploads so a config larger than the 64 KiB control-request limit still works. The manifest declares `browserAssembly`, `browserSdkVersion: 1` and the fixed assembly/id names Quasar validates.
- Reworked the Quasar page UX: hero and brand, server picker, summary cards, icon tabs, explicit loading/empty/error states, config search and section navigation, switches and segmented enum controls, profile toolbar, modal confirmations, copy actions, homes/logs/migration/commands/status cards, responsive layout and a richer client-side stylesheet.
- Added a test-identity build switch (`-p:EssentialsTestIdentity=true`): distinct Quasar id/name/route, worker and browser assembly names, companion id, Magnetar plugin id/assembly, server data folder and Discord command. Test manifests live in `tests/test-identity` and `quasar-plugin.test.json`; production identity is unchanged. The server plugin also detects the test identity from an `EssentialsTest` assembly-name prefix, so a Magnetar dev folder built from the same source works without the compiler switch.
- Added a local, git-ignored `Directory.Build.props.user` and reference Magnetar folder so the solution builds on this machine.
- Added `tests/Essentials.Tests` with 33 tests: command path matching, permission precedence, the end-to-end guard through the host dispatcher, config validation, legacy import mapping, `WorldSession` and `LocalClock`.
- Review pass (manual checklist): fixed config clobbering after import, partial config apply, non-atomic config/homes saves, unsafe Discord command execution, Discord role rule matching, page authorization and fail-safe installation of the permission guard.
- Fixed the 48 repository ruff findings in the Python integration rig: moved the `rock` fixture and asteroid helpers to `conftest.py`, bound loop variables in callbacks, logged swallowed polling errors, replaced the lambda helper, modernized imports and `re` aliases, parenthesized implicit string concatenations and combined `endswith`. Also fixed the every-rule `B905` strict-zip sites, `TRY300` try/else shapes and the `PLW0603` player cache.
- Added the ship fixer safe spawn search (moving ships, `AlwaysRespawnInPlace`, `SafeSearchRadius`), connector-docked inclusion, and unconditional pilot ejection.
- Added block and cleanup presets: stored named presets, per-item/target delays, shared conditions, `!ess admin runpreset|runcleanup|presets|cancelpreset`, and the same StepDirector queue as auto commands. Block commands now accept cleanup-style conditions.
- Moved every command body from `ServerPlugin/Commands` to `ServerPlugin/Features/Core/EssentialsModule`, with `Features/Administration` and `Features/Automation` alongside it.
- Registered every command module in the auto-command dispatcher, so steps can call `!ess admin refill`, `!ess admin permissions` and the other separate feature modules.
- Added whole-server homes backup/restore through Quasar and migrated legacy `Essentials.Homes.xml` / `Essentials.KnownSteamIds.txt` into `UserData/Essentials/`.
- Added continuous homes central sync: `HomeLocation.UpdatedUtc`, deletion tombstones, `HomeStore.ExportAll`/`ImportAll`, the Quasar central store and a 15-second sync service. Newer records win; deletions propagate; the server's rank limit still caps what it accepts.
- Added named config profiles in the Quasar Config tab; profiles are stored in the Quasar install folder and load into the editor before apply.
- Generated `Docs/Commands.md` from the source (`python tests/generate_commands_doc.py`) and updated the README, Auto Commands, Docs index and integration tests to the admin namespace.
- The scheduler is now the full synthesis: `Shared/Core/StepDirector` owns runs, delays, world-generation checks, cancellation, caps and shell waits (background waiter + completion queue); `AutoCommandRuntime` owns one stable config identity and the trigger schedule; `AutoCommandExecutor` is a thin client that samples game facts, evaluates triggers and owns the step actions. `VoteService` is a separate clock-driven state machine. `SchedulerSnapshot` is the single observation model used by chat, Quasar and Discord.
- Auto commands now have a stable `Id`, assigned on load/import when empty and preserved across renames and config applies. `RunningSequence` was deleted; there is one run owner.
- Created the plan documents:
  - `Docs/Plans/EssentialsMerge/README.md`
  - `Docs/Plans/EssentialsMerge/Commands.md`
  - `Docs/Plans/EssentialsMerge/Features.md`
  - `Docs/Plans/EssentialsMerge/Config.md`
  - `Docs/Plans/EssentialsMerge/Testing.md`
  - `Docs/Plans/EssentialsMerge/Review.md`
  - `Docs/Plans/EssentialsMerge/Handover.md` (this file)
- Updated `Docs/README.md` and `AGENTS.md` to point at the plan.

---

## 4. Next actions

### Phase 0 — preserve and scaffold

1. Review the Sens Essentials WIP commit `496c7dd` on `fix/cancel-reentrancy`.
2. Build it on a machine with the game/Magnetar paths set up; run `Tests/SensEssentials.Tests`.
3. Fix build/test failures on that branch. Do not copy unfinished code.
4. `qm_essentials` now has `Features/Core/` and `Features/Administration/`; add the remaining group folders as modules move.
5. Decide the scheduler path described below before copying `StepDirector`.
6. Remove `TorchPlugin` and Torch-only code from any copied source.
7. The shared config model stays the PluginSdk `PluginConfig`; parity tests are still to be written.
8. The command-namespace static test exists in `tests/commands.py`; add `scripts/test.ps1`/`test.sh`.

### Phase 1 — config

1. Define feature config sections in `Shared/Config/PluginConfig.cs` (done by tab/section).
2. The flat model is composed in one file; a per-feature split is still planned.
3. The `MagnetarConfig` wrapper is not needed because the PluginSdk model is the wrapper; parity tests remain.
4. `ConfigValidator` and `!ess admin configcheck` are implemented.

### Phase 2 — migration

1. The importer handles Sens Essentials Magnetar, the Torch copy and qm Essentials. Senxs Utilities is not handled yet.
2. First-run detection, atomic save, verify, report and archive/delete are implemented.
3. `!ess admin importconfig check|apply` is implemented.

### Next

1. **Scheduler:** the full synthesis is in place. A future change can still split the pure trigger evaluator out of `AutoCommandRuntime` if the rule set grows; the current runtime is already driven by `TriggerFacts` and a fake clock.
2. **Feature folders:** the command bodies now live under `Features/Core/EssentialsModule/`, with `Features/Administration`, `Features/Automation` and `Features/Core` in place. The remaining work is to split the one large `EssentialsModule` partial into domain feature classes.
3. **Homes central sync:** Quasar now keeps a central store of homes and tombstones and syncs it to every connected server every 15 seconds. The server's HomeStore applies only newer records and enforces the per-player limit on import. What remains is conflict reporting in the UI when a rank limit drops a central home.
4. **Discord:** run `/essentials` and the log relay against a live bot. `IQuasarDiscordChannels` does not resolve mentions, so role/user pings are listed but do not ping; add a mention-capable post path in Quasar or accept the limitation.
5. **Quasar profiles/shared configs:** named config profiles can be saved, loaded and deleted in the Quasar Config tab, stored under Quasar's install folder. What remains is assigning a profile to a server/group automatically instead of applying it by hand.
6. **Presets/conditions:** block and cleanup presets are ported (`!ess admin runpreset`, `runcleanup`, `presets`, `cancelpreset`) with per-item delays and conditions. The remaining gap is the condition-driven block selector UI, which is currently the config JSON editor.
7. **Tests:** the Python rig is statically updated for the new command namespace, `UserData/Essentials/` paths, the StepDirector scheduler, presets, MOTD/stop-ships, the admin overview, and the new admin surfaces; new `test_presets.py` and `test_new_admin.py` cover presets and permissions/config/Discord. The Python rig's `ruff check tests setup.py` is clean. The C# tests cover the Quasar 1.7 browser route, assembly/id declaration, operation registration, upload operations, the config envelope mapping, the test manifest and the Discord interaction prefix. Linux checks now pass: server Release build 0/0, Quasar build 0 errors, net10 tests 107/107, 533 Python tests collected with the moved `rock` fixture resolving, and the Quasar 1.7 container health/plugin discovery. The full Python game rig still needs a Space Engineers client plus Pulsar/Remote (the Docker images have the server/Proton side only), and the authenticated Quasar page still needs a configured admin data dir.
8. **Docs/release:** fill the `Essentials.xml` commit hash and add a `quasar-hub.xml` descriptor when releasing. The deep review is recorded in [Review.md](Review.md) §5 and the UX/test-identity pass in §6; the remaining review items are the live checks and the tool gaps listed there. The manual checklist is [ManualLiveTest.md](ManualLiveTest.md).
9. **Manual Quasar UX review:** the test instance is `http://127.0.0.1:8091/essentials-test` (`essentials.quasar.test`, `Essentials Test`); the checklist is [ManualLiveTest.md](ManualLiveTest.md) (a copy also exists at `E:\QuasarTest\ESSENTIALS-LIVE-TEST.md`). Production identity and route `/essentials` remain separate. The prepared `server-e8899c42d7dc` is running with the **Essentials Test** dev folder selected in the `essentials test` Quasar profile; the dev folder is registered in `E:\QuasarTest\Data-Essentials\dev-folders.json` and points at the source snapshot `E:\QuasarTest\essentials-test-dev`. Quasar regenerates the Magnetar profile on every start and drops unknown `Local` entries, so the test companion must be a dev folder there. `state.read` returned `plugin: EssentialsTest`, `enabled: true`, `worldLoaded: true`.

Follow the phases in [README.md](README.md). Keep this handover updated after each work session.

---

## 5. Key paths

| Purpose | Path |
|---|---|
| qm repo | `C:\Development\Development\Public\qm_essentials` |
| qm current main | branch `main`, commit `f282ae8` |
| qm merge branch | `merge/sensessentials` |
| Sens Essentials repo | `C:\Development\Development\Public\SensEssentials` |
| Preserved worktree | `...\SensEssentials\.claude\worktrees\cancel-reentrancy` |
| Preserved WIP commit | `496c7dd` |
| Magnetar source | `C:\Development\Development\Public\magnetar` |
| Quasar source | `C:\Development\Development\Public\quasar` |
| Quasar browser contract | `Contracts/EssentialsQuasarUi.cs` |
| Quasar worker adapter | `QuasarPlugin/Essentials.Quasar` |
| Quasar browser assembly | `QuasarPlugin/Essentials.Quasar.Browser` |
| Orion ship fixer reference | `...\UpsideDown\Orion\OrionPlugin\...\FixShipPlayerCommands.cs` |
| UD ship fixer reference | `...\UpsideDown\UD_ShipFixer` |

Important existing qm areas:
- `ServerPlugin/Commands` — current command bodies to move into features.
- `ServerPlugin/AutoCommands` — current scheduler to replace with `StepDirector`.
- `ServerPlugin/ShipFixer` — current ship fixer core.
- `ServerPlugin/PcuTransfer` — current PCU/ownership.
- `ServerPlugin/Regions`, `SafeZoneStationGpsCommands`, `EconModule`, `BlocksModule`, `CleanupMaintenanceCommands`, `VoxelCommands`.
- `tests/` — Python integration rig.
- `Docs/Commands.md` - current command reference, generated from the source.

Sens Essentials references:
- `Shared/Core/StepDirector.cs`, `WorldSession.cs`, `LocalClock.cs`.
- `Shared/Config/AutoCommand.cs`, `EssentialsConfig.cs`.
- `Shared/Conditions/*`.
- `Shared/Features/*`.
- `Shared/Discord/*` (webhook code to replace).
- `QuasarPlugin/*` (UI code to port later).
- `Tests/SensEssentials.Tests/AutoCommandTests.cs` (42 cases).

---

## 6. Defaults

| Setting | Default |
|---|---|
| `ShipFixerPlayerTransferEnabled` | true |
| `ShipFixerAdminTransferEnabled` | true |
| `ShipFixerTransferRequiresPcu` | true |
| `ShipFixerTransferForceEnabled` | false |
| `ShipFixerSpeedThresholdMps` | 5 |
| `ShipFixerIncludeConnectorDocked` | false |
| `ShipFixerAlwaysRespawnInPlace` | false |
| `ShipFixerSafeSearchRadius` | 750 |
| `ShipFixerParallelPaste` | true |
| Eject pilots | always |
| `HomeCooldownSeconds` | 60 |
| `EnableHomeCombatBlock` | true |
| `HomeCombatBlockSeconds` | 30 |
| `HomeEnemyDistance` | 500 |
| `EnableCommandPermissions` | false |
| Discord log settings | Essentials config |
| `ImportMode` | Archive |

---

## 7. Warnings

- **No remote pushes.** This branch and the Sens Essentials WIP commit are local only.
- The Sens Essentials WIP commit is unverified for the full plugin. Its scheduler test project passes 42/42 on net48 and net10.
- **Build setup on this machine:** the solution builds against `C:\Development\Development\Public\GridGenerator\server\ds\DedicatedServer64` and a local reference folder at `C:\Users\rober\AppData\Local\Temp\opencode\magnetar-ref` holding `Libraries/MagnetarLegacy/PluginSdk.dll` and `Libraries/MagnetarInterim/PluginSdk.dll`. Both are set in the git-ignored `Directory.Build.props.user`. On another machine set the real paths, as documented in [Handover §7](#7-warnings).
- Do not copy the Sens Essentials Torch host or WPF UI.
- Do not copy webhook code.
- Do not reintroduce `!fixship`, `!reload`, `!stone`, `!cleanup` or other root commands.
- Do not add Quasar aliases for old commands.
- Do not let the cluster work block the UI or v2.0.
- Keep the game thread for game state; do not move waits/HTTP/file I/O onto it.

### 7.1 Manual review record

| Item | Result |
|---|---|
| Date / commit | 2026-11-24, `157b354` plus the uncommitted Python, UX and test-identity changes (Quasar 1.7 migration and deep-review fixes) |
| Concurrency | Companion calls marshal to the game thread; no `.Result`/`.Wait` in new code; log buffer capped at 1000 entries; upload bodies are staged by Quasar before commit |
| Lifecycle | `WorldSession.Begin/End` on load/unload; auto-command runs and schedules cleared on a world change; the browser page cancels its SDK calls on dispose |
| Errors | Features catch and log; the permission guard fails open with a warning; SDK operations throw `QuasarOperationException` with 4xx for bad input and refused server work |
| Persistence | Config and homes saves write a temp file and replace; import verifies before archiving; imported config is applied to the live copy; profiles and homes backups stay in Quasar's install folder |
| Security | Player/game-role rules; Discord actions require guild Administrator or an explicit role rule; page and config/home read/backup operations require `CanEditConfigs`; home deletion, log drain/post, commands and imports require `CanControlServers`; the browser never receives game state except through authorized operations; no webhooks |
| Host API | `PluginSdk` only; the permission guard is installed separately and can fail without stopping the plugin; the browser assembly references no Quasar server types |
| Performance | Per-frame auto-command update is one timestamp comparison when idle; Discord relay polls every 5 s; large config/profile/log bodies use SDK uploads rather than the 64 KiB control frame |
| Tests | 107 net10 and 81 net48 unit tests (scheduler, async shells, runtime triggers, votes, presets, homes merge, profiles, permissions, config, import, snapshots, Quasar browser route/id/operation/upload contracts, corrupt/atomic store handling); command scanner; `ruff check tests setup.py` clean; Linux server/Quasar builds (0/0 and 0 errors), Linux net10 107/107, 533 Python tests collected with `rock` resolving, Quasar 1.7 container health/plugin discovery; Quasar UX and test-identity builds 0 warnings/0 errors, 8091 `/essentials-test` 200 |
| Deferred | Manual Quasar UX review, live Discord run, live Linux integration rig, remaining feature-folder moves, release descriptor |

---

## 8. Session log

| Date | Action | Next |
|---|---|---|
| 2026-11-23 | Reviewed both repos, docs, tests, PluginSdk; created merge plan; preserved SE worktree as `496c7dd`; ran SE scheduler tests (42/42 net48+net10); created `merge/sensessentials`; wrote plan docs; no remote operations | Review/build SE WIP; scaffold feature folders and copy scheduler |
| 2026-11-23 | Applied `!ess`/`!ess admin` namespace migration; removed short roots; added admin overview and admin homes commands; command scanner passes | Commit command migration; port scheduler and features |
| 2026-11-23 | Added MOTD/backpacks/stop ships/suit refill; homes cooldown/combat/rank limits/admin commands; ship fixer transfer and config; scanner 181 commands | Port scheduler, conditions/presets, permissions, config import, UI, Discord |
| 2026-11-23 | Fixed build against a local dedicated-server reference; added permissions, config import, Discord log relay, companion operations, native Quasar page, `/essentials` Discord command and log relay; solution builds; scanner 190 commands | Scheduler decision, feature folders, homes central sync, tests, docs, review |
| 2026-11-23 | Added 33 unit tests; homes backup/restore; atomic saves; fail-safe permission guard; Discord and page authorization hardening; manual review pass; solution builds and tests pass | Live Bot/Quasar run, remaining feature-folder moves, command reference, review-skill report |
| 2026-11-23 | Ship fixer safe spawn/connectors/eject-always; all command modules in the auto dispatcher; legacy homes/known-id migration; generated command reference; README/docs/tests updated to the admin namespace; clean build and 33/33 tests | Run the Python rig on Linux, finish feature folders, live Discord/Quasar validation, homes central sync |
| 2026-11-23 | Replaced the auto-command runner with `StepDirector` + `AutoCommandRuntime` + `VoteService` + `SchedulerSnapshot`; async shell waits; stable command IDs; Quasar Automation tab and Discord snapshot; 74/74 tests | Live integration run, feature folders, homes central sync, review report |
| 2026-11-23 | Added block/cleanup presets and condition-aware block commands; moved command bodies into `Features/Core/EssentialsModule`; 194 commands, 81/81 tests | Live integration run, split feature classes, homes central sync, review report |
| 2026-11-23 | Added homes timestamps/tombstones, server import merge and Quasar central sync service; 84/84 tests | Live integration run, split feature classes, review report |
| 2026-11-23 | Added named config profiles in Quasar; 87/87 tests | Live integration run, split feature classes, review report |
| 2026-11-24 | Added `!ess admin discord` overview/test commands; 196 commands; docs regenerated | Live integration run, split feature classes, review report |
| 2026-11-24 | Audited and updated the Python rig: config/home/export paths, command strings, scheduler/MOTD/stop-ships expectations, preset and admin coverage, probe reset for runtimes; 88/88 C# tests, Python files compile | Live Linux integration run, review report |
| 2026-11-24 | Split the Quasar plugin for 1.7's WASM dashboard: browser assembly, worker adapter, 21 SDK operations, upload path for large config/profile/log bodies; fixed plugin-id and entry-assembly manifest mismatches; 100/100 C# tests | Live Quasar/Discord run, live Linux rig run, review report |
| 2026-11-24 | Ran the deep review: fixed log-drain response mismatch, wrong-server selection and stale config, CTS disposal, invariant/rejected numeric parsing, profile atomic-write failures and corrupt-file recovery, homes restore tombstone semantics, homes central save retries/unbounded server set, Discord post results, input caps and operation deadlines; added net48 tests; 107 net10 / 81 net48 tests, 0 warnings | Live Quasar/Discord run, live Linux rig run, release metadata |
| 2026-11-24 | Fixed the 48 repository ruff findings in the Python integration rig: moved the `rock` fixture and asteroid helpers to `conftest.py`, bound loop captures, logged swallowed polling errors, removed the lambda helper, modernized imports and `re` aliases, and parenthesized implicit concatenations; also fixed the every-rule `B905`/`TRY300`/`PLW0603` findings; `ruff check tests setup.py` clean; review and handover updated | Live Quasar/Discord run, live Linux rig run, release metadata |
| 2026-11-24 | Docker/Linux validation: server Release build 0 warnings/0 errors; Quasar build 0 errors (one warning in Quasar abstractions); net10 tests 107/107; 533 Python tests collected with the moved `rock` fixture resolving; 2/2 doc tests; Quasar 1.7 container health ok and plugin discovered/shadow-copied | Full Python rig with a game client; authenticated Quasar page; live Discord; release metadata |
| 2026-11-24 | Reworked the Quasar UX (shell, server picker, summary cards, icon tabs, explicit states, config search/switches/segments, profile toolbar, modal confirmations, copy actions, homes/logs/migration/commands/status cards, responsive CSS); added the test-identity build switch and manifests; production and test builds 0 warnings/0 errors; C# tests 107/81; 8091 serves `/essentials-test` (production `/essentials` 404); manual checklist written | Manual UX review on 8091; live game rig; Discord; release metadata |
| 2026-11-26 | Merged upstream `CometWorks/essentials` `main` (1.1.4: station safe zones survive `!fixship`, PR 19 and 20) into the branch. Ours stays 1.2.0. `ShipFixerCore.cs` resolved by hand: the zone capture/restore wraps our safe-spawn shift and transfer, and the captured zone entity shifts with the grid group (`ShipFixerSafeZones.Shift`). The 8 safe-zone tests are ported to `!ess fixship`; `Docs/Commands.md` regenerated (196). Build 0/0; tests 115 net10 and 87 net48. The safe-zone cases need the live rig and have not run | Commit the merge when told; live rig |

### How to resume

1. Read this file.
2. Read [README.md](README.md) and the relevant detail document.
3. Check `git -C C:\Development\Development\Public\qm_essentials status` and branch.
4. Check the Sens Essentials worktree commit `496c7dd` and its build/test state.
5. Continue from the first unchecked item in §4.
6. Update this file at the end of the session with what changed and what is next.
