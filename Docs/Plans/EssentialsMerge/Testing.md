# Testing and Review Plan

## 0. Verified so far

| Date | Check | Result |
|---|---|---|
| 2026-11-23 | Sens Essentials `AutoCommandTests` (scheduler, cancellation, reentrancy, world unload, timed/scheduled overlap) | **42/42 pass on net48 and net10** |
| 2026-11-23 | `dotnet build Essentials.sln -c Debug` (server net48+net10 and Quasar UI net10) | **Build succeeded** |
| 2026-11-23 | `dotnet test tests/Essentials.Tests` (command paths, rule matching, config validation, legacy import mapping) | **24/24 pass** |
| 2026-11-23 | `dotnet test tests/Essentials.Tests` (adds director, async shell waits, runtimes, triggers, votes, snapshots) | **74/74 pass** |
| 2026-11-23 | `dotnet test tests/Essentials.Tests` (adds presets; 194 commands) | **81/81 pass** |
| 2026-11-23 | `dotnet test tests/Essentials.Tests` (adds homes central merge) | **84/84 pass** |
| 2026-11-23 | `dotnet test tests/Essentials.Tests` (adds config profiles) | **87/87 pass** |
| 2026-11-24 | `dotnet test tests/Essentials.Tests` (adds stale-home resurrection regression) | **88/88 pass** |
| 2026-11-24 | `dotnet test tests/Essentials.Tests` (adds Quasar 1.7 browser route, manifest/id, operation registration, upload and config-envelope tests) | **100/100 pass** |
| 2026-11-24 | `dotnet test tests/Essentials.Tests` (deep-review fixes, net48 test target, profile/store failure tests) | **107/107 net10 and 81/81 net48 pass** |
| 2026-11-24 | `tests/commands.py` static command scanner | **196 commands, admin-path rule passes** |
| 2026-11-24 | Linux `dotnet build ServerPlugin/ServerPlugin.csproj -c Release` in `mcr.microsoft.com/dotnet/sdk:10.0`, with the DedicatedServer64 and Magnetar Interim references mounted | **Build succeeded, 0 warnings, 0 errors** |
| 2026-11-24 | Linux `dotnet build QuasarPlugin/Essentials.Quasar/Essentials.Quasar.csproj -c Release` against the Quasar source | **Build succeeded, 0 errors**; one CS0108 warning in `Quasar.Plugin.Abstractions`, not Essentials |
| 2026-11-24 | Linux `dotnet test tests/Essentials.Tests` net10 (`TargetFrameworks=net10.0`, `RuntimeIdentifier=linux-x64`) | **107/107 pass** |
| 2026-11-24 | Linux Python collection with stub `se_remote` and slot in `plugincheck-magnetar-legacy` | **533 tests collected**; setup plan resolves `rock` from `conftest.py` for `test_grids` and `test_voxels`; **2/2** `test_commands_doc` pass |
| 2026-11-24 | Quasar 1.7.0.4 container smoke test with a fresh data dir | `/api/health` ok; `essentials.quasar` discovered and shadow-copied; authenticated `/essentials` page not checked |
| 2026-11-24 | Quasar UX rewrite, production build | **0 warnings, 0 errors** |
| 2026-11-24 | Quasar test-identity build (`-p:EssentialsTestIdentity=true`) | **0 warnings, 0 errors**; test worker/browser assembly names and `/essentials-test` route |
| 2026-11-24 | C# tests after the UX, identity, config-apply and flags fixes | **115/115 net10 and 87/87 net48 pass** |
| 2026-11-24 | C# tests with `-p:EssentialsTestIdentity=true` | **115/115 net10 and 87/87 net48 pass**; test manifest, route, assembly names and Discord prefix verified |
| 2026-11-24 | Windows Quasar 1.7 test instance on 8091 | `/essentials-test` **200**, production `/essentials` **404**, `PluginCount=1` |
| 2026-11-24 | Manual Quasar UX checklist | **Pending UI click-through**; companion/API Phase B verified; [ManualLiveTest.md](ManualLiveTest.md) (copy at `E:\QuasarTest\ESSENTIALS-LIVE-TEST.md`) |
| 2026-11-24 | 8091 `server-e8899c42d7dc` with the **Essentials Test** dev folder | **Compiled and loaded 6 plugins including `EssentialsTest`; `state.read` returned `plugin: EssentialsTest`, `enabled: true`, `worldLoaded: true`** |
| 2026-11-24 | Headless Chrome against `/essentials-test` | **Host sidebar links stay on their pages; config section buttons scroll in place and keep `/essentials-test`; plugin state loads** |
| 2026-11-24 | Structured Player Permissions editor | **Add/edit/apply round-trip; `state.read` returned the saved rule; removed and applied again** |
| 2026-11-24 | Config hero at 2361 px, dark theme | **Both rounded corners, no right-hand strip** |
| 2026-11-24 | Config apply list replacement | **Removed all permission/cleanup rows and applied; `state.read` counts returned to 0 with no duplicates** |
| 2026-11-24 | Nested cleanup preset editor | **Targets/Conditions tables, condition dropdowns, default delays; add/apply/read-back** |
| 2026-11-24 | Permission rule table and command datalist | **196 command suggestions; add/apply/remove round-trip** |
| 2026-11-24 | Auto command Day Of Week flags | **Tuesday + Wednesday checkboxes; applied config read back `"Tuesday, Wednesday"`; day-match unit data covers combined days** |

Commands:

```powershell
dotnet build Essentials.sln -c Debug
dotnet test tests/Essentials.Tests/Essentials.Tests.csproj -c Debug
python -c "import sys; sys.path.insert(0, r'tests'); import commands; print(len(commands.all_commands()))"
```

The test project needs `PluginSdk.dll`; it reads the Interim copy for net10 and the Legacy copy for net48 from the git-ignored `Directory.Build.props.user`. Quasar-only tests run on net10; the server tests run on both targets.

The Linux checks ran in `mcr.microsoft.com/dotnet/sdk:10.0` with the Windows DedicatedServer64 and Magnetar reference folders mounted read-only and the repo mounted read-write. The Linux test target was pinned with `-p:TargetFrameworks=net10.0 -p:RuntimeIdentifier=linux-x64`; net48 only runs on Windows. The Python collection used a stub `se_remote` and a stub `slot.sh`, not the live game clients.

## 1. Goals

Tests are a product feature, not an afterthought. They exist to:
- catch breakage when Magnetar, Quasar or Space Engineers change;
- prove each command's permission and behaviour;
- prove config migration and rollback;
- prove the scheduler, permissions and Discord rules;
- let anyone forking the repository run the same checks.

More tests, not fewer.

---

## 2. Test layers

### 2.1 Unit tests

Location: `tests/Essentials.Tests/` (or per-feature unit test files).

Cover:
- `StepDirector`, `AutoCommand`, `WorldSession`, `LocalClock` (port the 42 Sens Essentials tests first);
- the ported scheduler: order, delays, cancellation, reentrancy, world changes, run caps, async shell waits;
- `AutoCommandRuntime`: on-start, timed, scheduled, player/grid count and sim-speed triggers with a fake clock and facts;
- `VoteService`: ratio, one vote at a time, cancel/reset, with a fake clock;
- presets: command building, quoting, delays and validation;
- `SchedulerSnapshot`: stable IDs and the chat/UI observation model;
- time format, vote math, sim-speed state;
- config model defaults, validation, parity and round-trip;
- config import for every legacy format and command translation;
- condition parsing and evaluation with stand-ins;
- preset builders;
- ship-fixer spawn/location decisions that are pure;
- homes limits/cooldown/combat rules;
- permission rule matching (player, game role, Discord role, precedence);
- Discord command/autocomplete/modal handlers with fakes;
- Quasar UI operation handlers with fake store/sync;
- the Quasar 1.7 browser contract: separate browser assembly, `/essentials` route and policy, plugin/browser assembly ids, every registered operation, JSON and upload operation kinds, and large config/profile/log uploads.

### 2.2 Integration tests

The Python rig is updated for the merged plugin: `data/Essentials/Essentials.cfg`, `Essentials.Homes.xml` and `ExportedGrids`, the `!ess` / `!ess admin` command strings, the snapshot-based probe, removal of the old scheduler fields, MOTD/stop-ships expectations, and new preset/admin tests. A live Linux run is still required.

Location: `tests/` (existing Python rig).

Reuse:
- `tests/rig.py` — server + client process setup;
- `tests/session.py` — clients, chat, probes;
- `tests/prefabs.py` — grids;
- `tests/world.py` — identities/factions;
- `tests/conftest.py` — session/reset.

Rewrite:
- config path and schema setup;
- command strings to `!ess` / `!ess admin`;
- expected replies where behaviour changes.

Cover every feature:
- auto commands, voting, presets, conditions;
- MOTD, backpacks, stop ships, suit refill;
- homes (add/list/del/goto, cooldown, combat, rank limit, admin commands, restart);
- ship fixer (base preserves ownership, transfer, force, PCU limits, voxel/station exact, moving safe search, eject);
- PCU/ownership and entities/grids/teleport;
- regions, safe zones, stations, GPS, economy;
- blocks, cleanup, voxels;
- permissions (player/game role/Discord role; allow/deny/wildcard/precedence);
- config import (SE Torch/Magnetar, qm, old Torch Essentials, Senxs), archive/delete, rollback;
- command namespace rule (player/admin paths).

### 2.3 UI tests

- Browser SDK operation tests (done in C# with a fake companion and Discord channel).
- Browser assembly route, authorization and operation-registration checks (done).
- Config editor validation, dirty state, import/export.
- Optional Playwright run against a local Quasar 1.7 WebAssembly dashboard; the page must load from the delivered browser assembly and call `quasarSdk.request`/`quasarSdk.uploadJson`.

### 2.4 Discord tests

- Unit-test command handlers, autocomplete, modals and permission checks with fake interactions/channels.
- Manual guild test for registration and posting.
- Verify no webhook code/config remains.

### 2.5 Performance tests

- Cleanup scan on a large world within a budget.
- Config load/save and import time.
- Scheduler idle cost (no allocations per frame when nothing is due).
- Log buffer memory cap.

---

## 3. Static checks

Add project-specific checks to the test/review scripts:
1. Every command with permission Moderator+ has a path starting `admin `.
2. Every path starting `admin ` requires Moderator+.
3. Every command appears in the command reference.
4. Every command has a permission test.
5. Every feature has an integration test.
6. No `Task.Wait`/`.Result` on the game thread.
7. No `async void` outside event handlers.
8. No game API calls from background threads.
9. No hardcoded local paths.
10. No webhook URLs or webhook code.
11. Config parity/round-trip passes.
12. No unbounded queues/buffers.

---

## 4. Review skills only

Use the review skills for stage-1/stage-2 reviews in report mode. Do **not** implement core leasing, gate records, nonces or slot checks.

Add:
- `scripts/review.ps1` / `scripts/review.sh`:
  - run stage-1 and stage-2 review skills when available;
  - run `PluginCheck`/static analyzers;
  - run the project review checklist;
  - write reports under `artifacts/review/`.
- `Review.md`:
  - how forkers run the reviews;
  - checklists from the deep-review packs: concurrency, lifecycle, errors, persistence, host API, inputs, security, performance, tests;
  - per-feature review notes.
- CI:
  - build;
  - unit tests;
  - static checks;
  - review report artifact (optional, when tools are available).
- No gate/lease/nonce logic.

---

## 5. CI and forkers

- `.github/workflows/ci.yml`:
  - Windows: build, unit tests, static checks.
  - Linux: build, unit tests, integration tests (self-hosted or manual).
  - Optional review job.
- `scripts/test.ps1` / `scripts/test.sh`:
  - build + unit tests + static checks;
  - `--integration` runs the Python rig when the prerequisites are present.
- `Docs/Testing.md` (this file) and `tests/README.md` explain prerequisites and environment variables.
- Forkers can run the same scripts; no private paths in the repository.

---

## 6. Regression tests

For every bug listed in the Sens Essentials changelog and every qm strict xfail, add a regression test. The expected fixes:
- MOTD on join, new-user MOTD;
- stop ships on start;
- backpack limit per player;
- `ownedby npc`;
- `identity clean 0` and online players;
- economy negative amounts and overflow;
- setrank numeric levels;
- shell script arguments;
- `entities eject all`;
- automation confirmations for destructive commands;
- condition group semantics;
- teleport groups/pilots;
- entity power/delete safety;
- voxel GPS formats/deleteStorage;
- blocks conditions/count/physics;
- config save atomicity.

Voxel area-reset xfails remain until verified.

---

## 7. Test inventory

| Area | Unit | Integration |
|---|---|---|
| Scheduler | yes | yes |
| Auto commands/voting | yes | yes |
| Presets/conditions | yes | yes |
| MOTD/backpacks/suit | yes | yes |
| Homes | yes | yes |
| Ship fixer | yes | yes |
| PCU/entities/grids/teleport | partial | yes |
| Regions/safezones/stations/GPS | partial | yes |
| Economy | yes | yes |
| Blocks/cleanup/voxels | yes | yes |
| Permissions | yes | yes |
| Config import | yes | yes |
| Discord | yes | manual |
| UI | browser contract + operations | optional Playwright |

---

## 8. Definition of done for tests

- Every command has a permission test.
- Every feature has at least one unit and one integration test.
- Config import has fixtures for every format.
- All strict xfails that the merge fixes are removed.
- Review scripts run for forkers.
- CI is green on Windows and Linux (where the integration rig is available).
