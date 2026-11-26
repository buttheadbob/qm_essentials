# Review Checklist

Use the review skills in report mode. This project does **not** use core leasing, gate records, nonces or slot checks.

---

## 1. How to run

- `scripts/review.ps1` / `scripts/review.sh` (to be added in Phase 0):
  - run the stage-1 and stage-2 review skills when available;
  - run `PluginCheck` / static analyzers;
  - run the checklist below;
  - write reports under `artifacts/review/`.
- If the review tools are not installed, run the checklist manually and record the result in the session handover.
- CI may run the static parts; agent-driven reviews stay manual or optional.

---

## 2. Core checks

### Concurrency
- No game API calls from background threads.
- No `Task.Wait` / `.Result` on the game thread.
- No `async void` outside event handlers.
- Scheduler runs due steps on the game thread only; waits use timestamps, not sleeps.
- Shell/HTTP/file I/O run on background threads and resume on the game thread.
- Cancellation and world unload stop queued work.

### Lifecycle
- Plugin `Init` / `Update` / `Dispose` are idempotent and exception-safe.
- World load/unload resets per-session state.
- Config changes apply without restart where intended.
- Feature registry starts/stops features in order.
- No leaked handlers, timers or processes.

### Errors
- Every feature catches and logs its own errors.
- One bad feature cannot disable the whole plugin.
- Player-facing errors are clear and do not leak secrets.
- No swallowed exceptions without a log.

### Persistence
- Config saves are atomic (temp + replace).
- Import verifies before archiving/deleting the source.
- Homes and other stores are atomic and restart-safe.
- No hardcoded local paths.
- File permissions protect secrets (Discord token in Quasar, not Essentials).

### Host API
- Only documented Magnetar/PluginSdk APIs, or clearly marked reflection with fallbacks.
- Harmony patches use `EnsureCode`, with Windows and Linux hashes.
- Command registration uses the `ess` root only.
- Mission screens fall back to chat.

### Inputs
- All command arguments validated.
- Quoted values, regexes and block names handled.
- Unknown conditions/actions abort safely.
- No unbounded data from player input.

### Security
- Permissions checked before actions.
- Discord role rules enforced.
- No `Allow *` without a loud warning.
- No arbitrary command/shell execution from Discord; allowlist only.
- Webhook code and URLs removed.
- No secrets in logs.

### Performance
- Cleanup/preset scans are chunked or bounded.
- No per-frame allocations when idle.
- Log buffers are capped.
- Config import does not block the game thread.

### Tests
- Every command has a permission test.
- Every feature has unit and integration coverage.
- Config import fixtures for every legacy format.
- Regression tests for fixed bugs.
- Review checks run for forkers.

---

## 3. Project-specific checks

1. Command permission >= Moderator => path starts with `admin `.
2. Path starts with `admin ` => permission >= Moderator.
3. No `!fixship`, `!reload`, `!stone`, `!cleanup` or other root commands.
4. No aliases or legacy command roots.
5. One file per feature by default; partial files only in the same feature folder.
6. Feature config, service, commands and tests are owned by the feature.
7. `MagnetarConfig` parity/round-trip test passes.
8. No webhook code or config remains.
9. `!ess admin` overview lists only commands the caller may use.
10. Config import archives/deletes only after a verified save.
11. Homes cross-server sync uses the Quasar central store, not cluster-only paths.
12. Ship fixer: base fixship preserves ownership; transfer is a separate command; voxels/station exact; eject pilots always.
13. Discord commands use autocomplete/choices, not guessed names.
14. Command reference matches the source.

---

## 4. Report

Record for each review:
- date, commit, reviewer;
- checks run;
- findings by severity;
- fixes made or deferred;
- remaining risk.

Add the summary to [Handover.md](Handover.md) at the end of the session.

---

## 5. Deep review record — 2026-11-24

**Scope.** Base `f31289b` (before the Quasar 1.7 migration), head `157b354` (local `merge/sensessentials`). Reviewed the browser assembly, worker adapter, shared contracts, SDK operations, profile/homes stores, Discord relay and the new tests. The Python lint cleanup and subsequent docs/test-record updates are uncommitted on top of `157b354`; the later Quasar UX rewrite and test-identity build switches are a separate scope in §6. No lease, nonce or gate record was requested, per this project's rules.

**Packs loaded.** Core P0–P18; `se-plugin` with `magnetar` and `quasar`; `dotnet-app` (Blazor/ASP.NET Core); `python` (existing integration rig). Skills used: `deep-review`, `se-dev-plugin-review` routing (no hub PR, so preview was not applicable), `se-dev-quasar-plugin`/Quasar docs and source, `se-dev-plugin-sdk`, and the decompiled Quasar browser SDK source. No code was run in a live Quasar, game server or Discord.

**Tool evidence.** `deep_tools.py` report mode with a temporary QuasarHub descriptor, `--skip-tests --skip-csproj-build` because its container test stage does not pass `QuasarPluginAbstractionsAssembly`. DeepScan compiled the Magnetar targets cleanly; the Quasar target is reported as a `plain` profile by the tool and therefore shows unresolved-reference diagnostics, so those were read as leads and verified against the real `dotnet build`. The base comparison could not run because the tool crashes on the base `quasar-plugin.json` string-form companion list. `gitleaks` over the working tree is clean after the rename below. The Python checker reports the existing `tests/` lint backlog and cannot run pytest here because `se_remote` is not installed.

**Findings fixed**

| Severity | Finding | Fix |
|---|---|---|
| High | The Logs tab’s `log.drain` call required `success:true`, but the server returned only `{ entries }`; every drain failed. | The server now returns `success:true`; the client still accepts the old shape. |
| High | A selected server that disconnected was silently replaced by the first connected server, leaving the previous config loaded and applicable to the wrong server. | A lost selection is cleared, never replaced; per-server config/status/profile/homes state is cleared on every change. |
| High | A failed profile write was swallowed and reported as saved; a corrupt profile file was silently replaced by the next save. | Profile writes use a unique temp file + replace, roll back memory on failure, move a corrupt file to `.bad`, surface the warning, and disable writes if it cannot be moved aside. |
| Medium | Homes restore applied the backup’s deletion tombstones, contradicting “restoring adds homes without removing”. | Restore uploads only the `homes` array; tombstones remain useful for central sync, not restore. |
| Medium | A failed central homes save was never retried, and `pushedServers` grew with every node incarnation. | Save failures are retried until they succeed; the pushed set is pruned to connected servers; load/save warnings are surfaced. |
| Medium | Manual log posting ignored Discord refusals and could post an unbounded number of entries. | At most 100 entries, each at most 4000 characters; posting stops at the first refusal; zero successes is a 502; the page removes only the posted prefix. |
| Medium | Numeric config fields silently became 0 on a parse failure and used the browser culture. | Parsing is invariant, rejects invalid/NaN/Infinity values, and rejects wrong JSON types for list/struct options. |
| Medium | The page disposed its cancellation source while an in-flight action could still read `Token`. | The source is cancelled but not disposed; it has no timer or wait handle. |
| Medium | No test target covered the Legacy runtime although the server ships on net48. | `Essentials.Tests` now targets net10 and net48; Quasar-only tests are excluded from net48. |
| Low | Homes backup overwrote its only file in place. | Unique temp file + replace. |
| Low | Discord command status/commands/autocommands/config-check could report a server error as empty success. | Each reply checks `success` and reports the server error. |
| Low | `EssentialsDiscordInteractions` triggered a gitleaks false positive. | Renamed to `EssentialsInteractionButtons`; scanning is clean. |
| Low | New store writes used the banned `File.WriteAllText` despite temp+replace. | Added `AtomicTextFile` using a `FileStream`/`StreamWriter` into a unique temp file; profiles, homes sync and backup use it or the same pattern. |
| Low | Profile and command inputs had no length bounds. | Server ID 256, profile/player/home 128, command 4000, import path 4096, log entry 10000 characters. |
| High | Every boolean checkbox was written as `false` because a checkbox `ChangeEventArgs.Value` is a `bool` whose text is `True`. | `SetBool` accepts the bool or a case-insensitive `"true"`. |
| High | “Save profile” uploaded the last loaded config, not the edits on screen. | A shared `BuildConfigFromEditor` builds the config for both save and apply. |
| Medium | Home delete used the currently typed player with a list loaded for someone else, and Delete all had no confirmation. | The loaded player is remembered, deletion is disabled when the box differs, and Delete all asks for a second click. |
| Medium | One global homes backup was overwritten by every server and could be restored into the wrong server. | Backups are one file per server; the page shows the selected server's path. |
| Medium | A failed homes push was never retried once the server was in `pushedServers`. | A failed import removes the server from the pushed set; the next tick retries. |
| Medium | Enum values were serialized as numbers while the editor selects names, so a non-default enum showed the wrong option. | The server's Quasar config/schema JSON now writes enum names; apply still accepts names. |
| Low | `logs.drain` was declared `Read` although it removes entries. | Declared `Change`, with a 60-second deadline and text that says draining removes them. |
| Low | Config validation problems were only rendered on the Status tab. | The problem list is rendered above all tabs. |
| Low | Discord home-delete confirmations did not record the invoking user. | The pending action records the user id and refuses another user's click. |
| Low | A duplicate Discord server display name silently chose the first node. | The command refuses an ambiguous name and asks for the list choice. |
| Low | Discord log-drain reported a companion error as “No pending log entries”. | It checks `success:false` and reports the server error. |
| Low | A recovered profile/central store kept its red warning forever. | A successful save clears `LoadWarning`. |
| Low | Server-switch stale profile/home warnings and config problems stayed on screen. | `ClearServerData` clears them; the new state load repopulates. |
| Low | A second corrupt file deleted the previous `.bad` copy. | Damaged files are moved to `.bad.<UTC timestamp>`. |
| Low | The temp-file “atomic” write never flushed to disk. | `AtomicTextFile` flushes the stream with `flushToDisk: true`; backups do the same. |
| Low | Import text told admins to restart although the importer applies live. | The server and page now say the imported values are live. |
| Low | The Homes tab could not distinguish “not loaded” from “no homes”, and a blank load did nothing. | It shows the loaded player or a validation notice; a blank load reports what to enter. |
| Low | A damaged homes backup produced a generic 500. | `JsonException`/IO errors become a 400 with a readable message. |
| Low | Reload/Rescan silently discarded unsaved config edits. | The first click warns; a second click discards and reloads. |
| Low | The profile-save upload ignored its commit cancellation token. | The token is checked before and after the store write. |
| Note | Home deletion, clearing and log drain require `CanControlServers`; backups/restore/config remain `CanEditConfigs`. | Matches the destructive/server-control split. |
| Note | The Discord `player` option now has real autocomplete. | Added the companion `players.list` operation and player choices by name/Steam ID. |
| Note | The Python integration rig carried 48 findings in the repository ruff run: import order, unused `noqa` directives, loop-variable closures, swallowed polling exceptions, unused unpackings, deprecated typing imports, a shadowed pytest fixture import, a lambda assignment, implicit string concatenation and a combined `endswith`. | Fixed all 48. The `rock` fixture and the asteroid helpers moved to `conftest.py`; loop captures are bound; polling errors are logged at debug level; imports and `re` aliases modernized. The every-rule pass also fixed five `B905` strict-zip sites, two `TRY300` try/else shapes and one `PLW0603` player cache. `ruff check tests setup.py` passes in the working tree. |

**Leads with verdicts.** `IDISP004` on `foreach` over `JsonElement.EnumerateArray()` is `not a problem` (the compiler disposes the struct enumerator); `MA0045` synchronous reads/writes in small startup/save paths are `intended`; `EPC12`/`ERP022` on user-facing store warnings and Discord replies are `intended` (the message is surfaced; the stores also expose `LoadWarning`); `RCS1047` on `…Async` methods returning `Task` is `not a problem`; `CA1873` on structured logging arguments is `not a problem`; `S2365` on `Names` is `intended` (returns a copy). The deep-review every-rule Python analyzer still reports test-style rules (`S101` asserts, `ANN`/`D` docstrings and annotations, magic values) that are intentional in the integration tests. Its non-style findings were triaged: `BLE001` on the rig's polling loops is intended (the Remote API drops connections while a world loads); `S603`/`S314`/`S106`/`S311` are intended for controlled test paths, local config files, the default test password and test entity ids; `DTZ005` follows the server's local time-of-day schedule; `E402` is a deliberate late import after `sys.path` setup. The `PLC0415` local imports were moved to the top or to `prefabs`, and the `B905`/`TRY300`/`PLW0603` findings were fixed. Batch has no checker and `shellcheck` is not installed, so those remain recorded tool gaps.

**Verification.** Windows: `dotnet build Essentials.sln -c Debug` and `-c Release` 0 warnings/0 errors; `dotnet test tests/Essentials.Tests` 107/107 net10 and 81/81 net48. Linux Docker: server Release build 0 warnings/0 errors, Quasar build 0 errors (one warning in `Quasar.Plugin.Abstractions`), net10 tests 107/107, Python collection 533 with the moved `rock` fixture resolving, and 2/2 doc tests. Quasar 1.7 container: `/api/health` ok and the plugin was discovered and shadow-copied. Command scanner: 196 commands. `ruff check tests setup.py`: clean in the working tree after the 48 repository fixes and the every-rule fixes. `gitleaks dir` over the repository: no leaks. `Docs/Commands.md` unchanged.

**Not checked / remaining risk.** Authenticated live Quasar 1.7 dashboard page (the container loaded and shadow-copied the package; the page was not opened); live Discord bot posting; live game server with clients and the Python integration rig (Linux, `se_remote`); the tool's Quasar target compile and base diff; Batch/Shell checkers (no Batch checker; `shellcheck` not installed); the deep-review every-rule Python analyzer's test-style rules. The original change had two independent fresh-eyes passes; the Python cleanup was reviewed in a focused pass and by a separate fresh-eyes agent. The `logs.post` manual path still uses the first enabled Discord channel rather than each entry's server-side handler set, and the relay remains best-effort when Discord rejects a drained entry; both are documented in the page text or warning log. `Essentials.xml` still carries its release-time `RepoId`/`Commit` placeholders and the QuasarHub descriptor is still to be added at release. A human must install the package in Quasar, open `/essentials`, verify page authorization, config apply, profile save/load/delete, homes backup/restore, log drain/post and the `/essentials` Discord actions.

## 6. Quasar UX and test identity — 2026-11-24

**Scope.** Uncommitted work after `db3f86a`: the Quasar page rewrite (`EssentialsPage.razor`, `EssentialsIcon.razor`, `OptionEditor.razor`, route wrappers, `essentials.css`) and the temporary test-identity build switch across the Quasar worker, browser assembly, companion, Magnetar server, manifests and tests. Report mode only; no gate, lease or nonce record.

**Checks.** Core passes P0-P18 with the `python` and `se-plugin`/`quasar` packs, the `dotnet-app`/`web` checks for the Blazor/WASM page, and the `se-dev-quasar-plugin` rules. The independent fresh-eyes pass completed and its findings are folded in below. Verified production and test-identity Release builds at 0 warnings/0 errors; Debug and Release C# tests at 115/115 net10 and 87/87 net48 with both identities; `/essentials-test` 200 and production `/essentials` 404 on the 8091 test instance; and the test manifest, route, assembly names, companion id and Discord interaction prefix through the contract tests. Static checks covered Razor compile, duplicate literal ids, CSS class coverage and the icon set.

**Findings fixed.**
- The plugin summary card inherited `ess-dot-*` classes and painted the whole card as a status dot; it now uses a separate summary tone.
- Config validation problems were only rendered on the Status tab; they are now global above the tabs and are cleared when the server state reloads.
- The command box updated `_command` only on blur, so Enter could run the previous command; it now updates on input.
- The backup path stayed stale after a successful backup; the page now parses the returned path.
- Importing a legacy config reloaded the state and could discard unsaved editor changes silently; the confirmation now names the discard, and profile load/save gained dirty/overwrite confirmations.
- The server menu had no Escape close and could stack under the sticky tabs; the app-level Escape handler and hero stacking fix both.
- The test identity could still read or move production legacy files; test legacy paths are now inside `EssentialsTest`, legacy migration is disabled for the test identity, and the test server uses its own assembly, manifest, data folder and companion id.
- Test/prod routes, assembly names and manifest values are now conditional and covered by the contract tests.
- The Discord interaction custom-id prefix and both button ids were hardcoded `essentials`; the test build would collide with a hub Essentials in Quasar's prefix-keyed handler table. They now come from `EssentialsIdentity.DiscordCommandName`, and a contract test covers the prefix.
- Profile delete and legacy import re-read the mutable name/path fields after the dialog; they now capture the value named in the dialog. The modal traps Tab/Shift+Tab, returns focus to the opener and the page warns on tab close while the editor is dirty.
- A second log drain silently replaced the previous unposted batch; drains now append with a 500-entry cap, and the notice reports the pending total.
- Server switching could clear the page while a busy action was running; selection now checks the busy guard before mutating state and the options are disabled during a request.
- The config-tab validate action was labelled as if it validated the editor; it now says **Validate saved config** and explains that unsaved edits are not checked. The boolean switch gets a visible focus ring, the tab/listbox ARIA misuse was replaced with navigation/group semantics, and the "Find servers" copy no longer promises companion filtering that the list does not perform.
- Enter in the command field could run the typed prefix instead of the datalist suggestion the player was accepting; it now runs only a complete known command, so the first Enter accepts the suggestion.
- `Plugin.Name`, the test manifest, the companion id and the Discord command now agree under `-p:EssentialsTestIdentity=true`.
- The nav item was registered in `QuasarNavZones.Tools`, which put it under **Infrastructure & tools**; it is now in `QuasarNavZones.Main` (top **Control plane** group).
- The test server's profile now selects the **Essentials Test** dev folder instead of relying on a Magnetar `Local` DLL. Quasar regenerates the Magnetar profile on every start and dropped the Local entry, so the server identity now detects the test identity from an `EssentialsTest` assembly-name prefix. The same source builds the production identity from `Essentials.xml` and the test identity from `EssentialsTest.xml` in a dev folder. Quasar loaded the dev folder and `state.read` returned `plugin: EssentialsTest`, `enabled: true`, `worldLoaded: true`.
- `List<Struct>` config options such as the player, game-role and Discord-role permission rules rendered raw JSON textareas. The schema now carries each struct member's label, kind, enum values/captions, suggestions and caption field, and the browser renders a typed editor with Add/Remove. Nested lists recurse into tables: cleanup/block preset targets, conditions and items use Condition/Selector dropdowns, default delays and row-level remove; permission rules use a Subject/Command/Allowed/Scope table with a 196-entry command datalist. A Player Permissions rule and a Cleanup Preset were added in the UI, applied, read back through `state.read`, then removed and applied again.
- Applying a config duplicated every list option. `ApplyConfig` populated a copy of the live config with Newtonsoft, which appends list items instead of replacing them, so each apply grew the permission and preset lists. It now deserializes a fresh `PluginConfig`; removing all rows and applying now leaves the lists empty, and adding one row leaves exactly one.
- `AutoDayOfWeek` was a single-choice enum, so a scheduled command could only run on one day. It is now a `[Flags]` enum (`All` plus Sunday..Saturday bits); `TriggerMath.DayMatches` is a bitwise test, `AutoCommand` defaults to `All`, and the schema marks flags so the editor shows seven checkboxes with a `Tuesday, Wednesday` summary. A test command saved and read back `DayOfWeek: "Tuesday, Wednesday"`; the scheduler unit data covers combined days.
- The Config tab now shows a short guidance banner, list Add buttons are named after the list ("Add cleanup preset"), and opening Automation or Commands loads their data without a separate click.
- The Config view appeared to have one clipped hero corner because the page tinted its own background and the hero shadow filled the right padding. The plugin background is now transparent and the hero shadow is removed, so the hero has the same two rounded corners in every tab.
- The Config tab's left section navigation used `href="#ess-section-..."` anchors. Because the host page sets `<base href="/">`, the browser resolved those links to `/#...`, left the plugin route and opened the Quasar dashboard. The section links are now buttons that scroll the target into view with the plugin's JS module, so the URL stays on `/essentials-test`; verified in headless Chrome. The buttons had also inherited Quasar's centered global button flex style; they are now explicitly left-aligned, compact, separated by group rules, scroll inside the sticky panel and carry an active-section accent.

**Verification.** `dotnet build Essentials.sln -c Release` and `-c Release -p:EssentialsTestIdentity=true`: 0 warnings/0 errors. `dotnet test tests/Essentials.Tests` Debug and Release, production and test identity: 115/115 net10 and 87/87 net48. `ruff check tests setup.py`: clean. 8091: `/essentials-test` 200, `/essentials` 404, `PluginCount=1`, stylesheet and `essentials.js` 200. The running test server compiled the `EssentialsTest` dev folder, loaded 6 plugins including `EssentialsTest`, and the test UI operation `state.read` returned `plugin: EssentialsTest`, `enabled: true`, `worldLoaded: true` for `server-e8899c42d7dc`. The structured editors were exercised end-to-end in headless Chrome: a Player Permissions table row with the command datalist (196 suggestions), a Cleanup Preset with nested Targets/Conditions tables and condition dropdowns (25 options), and an auto command with Day Of Week set to Tuesday + Wednesday; every case was applied and read back, then removed and applied again with list counts returning to zero. The Config hero was checked in the dark theme at 2361 px and has both rounded corners without the right-hand strip. Manual checklist: [ManualLiveTest.md](ManualLiveTest.md) and `E:\QuasarTest\ESSENTIALS-LIVE-TEST.md`.

**Remaining risk.** Headless Chrome verified the host sidebar navigation, the plugin route, the server selection and the config section scroll (the URL stays on `/essentials-test`); a signed-in human still needs the visual and authorization click-through in the manual checklist. Phase B is verified at the companion/API level against the running test server. The custom modal uses `role="dialog"` and a JS focus trap but not native `<dialog>.showModal()`; the host dialog service is not referenced. The test-identity files are uncommitted/untracked by design; they must be added when the work is committed.
