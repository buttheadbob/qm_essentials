# Essentials + Sens Essentials Merge Plan

**Status:** implementation is in progress on the local `merge/sensessentials` branch. The server
plugin, scheduler, permissions, config import, Quasar UI and Discord companion are in place and
build; 74 unit tests pass. Live game/Quasar/Discord integration is still pending. Sens Essentials
is not removed yet.
**Destination:** `qm_essentials` (this repository).
**Outcome:** one Magnetar server plugin, one native Quasar UI plugin and one Quasar companion plugin. Sens Essentials is removed after parity.

This is the master plan. The other documents in this folder are the detailed references:

| Document | Contents |
|---|---|
| [Commands.md](Commands.md) | `!ess` / `!ess admin` command namespace and old-to-new mapping |
| [Features.md](Features.md) | Feature-by-feature merge scope, status and reuse notes |
| [Config.md](Config.md) | Shared config model, `MagnetarConfig` wrapper, first-run import |
| [Testing.md](Testing.md) | Unit, integration, UI, Discord and review-skill checks |
| [Review.md](Review.md) | Review checklist and report format |
| [Handover.md](Handover.md) | Current state, next actions and session log |

---

## 1. Locked decisions

- **Destination is `qm_essentials`.** Sens Essentials is the source of the scheduler, config model, UI and several features; it is removed after parity.
- **No Torch support.** The Torch host, WPF tab and Torch command modules are not carried over.
- **One command namespace.** `!ess <command>` for player commands, `!ess admin <command>` for every command requiring Moderator or higher. No aliases, no legacy roots, no short forms.
- **Config:** Sens Essentials shared model as the single source of truth, plus a `MagnetarConfig` wrapper for Magnetar's built-in plugin config page.
- **UI last.** Build the server plugin, config migration, commands and tests first. Build the native Quasar UI after Quasar's native-component migration is ready. Do not rewrite the UI twice in MudBlazor.
- **No webhooks.** Discord is Quasar-bot only. Standalone servers have no Discord integration.
- **Ship fixer:** base fixship preserves ownership/PCU. Ownership transfer is a separate `!ess fixship transfer` action, gated by config and PCU/block limits. Voxels and station mode always respawn in place; moving ships use safe search unless the admin explicitly forces in-place respawn. Eject pilots always.
- **Permissions:** per-player, per-game-role and per-Discord-role rules. In-game enforcement through a Magnetar pre-command hook; Discord enforcement in the Quasar UI plugin.
- **Review:** use the review skills in report mode. No core leasing, gate records or nonce machinery.
- **Release only when everything is complete:** server, native UI, Discord bot, tests and docs.
- **Cluster is post-UI side-work**, alpha/Linux-only, and not part of v2.0 acceptance.

---

## 2. Why this architecture

The product needs the Sens Essentials management UI, not the generic Quasar schema form. It also needs the scheduler work already done on the Sens Essentials `fix/cancel-reentrancy` branch.

- **Scheduler:** `fix/cancel-reentrancy` already has `StepDirector`, `WorldSession`, `LocalClock` and 42 unit tests covering overlap, cancellation, reentrancy and world unload. That is the scheduler foundation.
- **Config/UI:** Sens Essentials already has the tabbed editor, warnings, shared configs, server assignment and import/export direction. The UI is being migrated to native Quasar components, so the merge waits for that and ports the editor once.
- **Feature code:** qm's command surface and most feature bodies are functional and tested. They move into feature files, with targeted fixes from Sens Essentials and Orion where qm is weak.
- **No Torch:** most of Sens Essentials' extra host burden disappears. The remaining structure is shared core + Magnetar host + Quasar UI/companion.

---

## 3. Repository layout

```
Shared/
  Core/                 IEssentialsHost, StepDirector, WorldSession, LocalClock, logging
  Config/               shared config model, enums, TimeFormat, validation
  Features/             engine-neutral feature logic
  Conditions/           condition framework
  Utils/                ownership, grid lookup, block lookup, helpers
ServerPlugin/
  Plugin.cs             entry point only
  Features/
    Core/               lifecycle, registry, config host, logging
    Administration/     Homes, Motd, Backpacks, SuitRefill, Info, Permissions, Discord, Migration
    Automation/         AutoCommands, Voting, Presets, Conditions
    Grids/              ShipFixer, PcuOwnership, Entities, Grids, Teleport, Blocks, Cleanup, Voxels
    World/              Regions, SafeZones, Stations, Gps, Economy
    Cluster/            after UI; alpha/Linux-only
QuasarPlugin/
  Essentials.Quasar/          worker adapter, companion channel, Discord, SDK operations
  Essentials.Quasar.Browser/  native UI page/components (WebAssembly browser assembly)
Contracts/                    shared DTOs and operation names
Tests/
  Essentials.Tests/           unit tests
tests/                        Python integration rig
```

### 3.1 One file per feature

Default: one `.cs` file per feature containing its config, service/runtime, commands, events/patches and registration. Features are grouped into the folders above.

Large features may use partial classes across a few files in the same feature folder. Example:

```
Features/Grids/ShipFixer/
  ShipFixer.cs              core + config + registration
  ShipFixer.Spawn.cs        spawn/location algorithm
  ShipFixer.Commands.cs     !ess / !ess admin fixship commands
```

These files are still one feature. Do not split a feature into unrelated `FeatureA`/`FeatureB` files.

### 3.2 Feature registry

`Features/Core/FeatureRegistry.cs` holds an explicit ordered list of feature instances. `Plugin.cs` only forwards `Init`, `Update` and `Dispose` to the registry. No feature scanning by reflection.

Each feature contributes its own `[CommandRoot("ess")]` command module; PluginSdk merges multiple modules under the `ess` root.

---

## 4. Command namespace

| Prefix | Audience | Permission |
|---|---|---|
| `!ess <command>` | Players | None / Scripter |
| `!ess admin <command>` | Admins | Moderator / SpaceMaster / Admin / Owner |

`!ess admin` with no subcommand shows the admin overview. `!ess help` shows player commands; `!ess admin help` shows admin commands.

See [Commands.md](Commands.md) for the full list and old-to-new mapping.

---

## 5. Config

The shared model is the single source of truth. Each feature file defines its own `<Feature>Config` class. `EssentialsConfig` composes them. `MagnetarConfig` is a flat PluginSdk wrapper for Magnetar's built-in config page; the Quasar UI uses the shared feature configs directly.

The new config folder is `UserData/Essentials/` (not the old root-level `Essentials.cfg`). This avoids collision when importing the old qm config.

See [Config.md](Config.md) for the model, paths, import flow and mapping.

---

## 6. UI plan

- **Not first.** Server, config, commands, migration and tests come first.
- Quasar 1.7 loads the page as a separate WebAssembly browser assembly; the worker adapter keeps game state, files, Discord and authorization.
- Split the Quasar UI plugin:
  - worker adapter (`Essentials.Quasar`): services, shared config store/sync, companion operations, Discord commands, SDK operations;
  - browser assembly (`Essentials.Quasar.Browser`): pages/components using `quasarSdk.request` and `quasarSdk.uploadJson`;
  - companion: the Magnetar `ServerPlugin` declared as the `"Essentials"` companion in `quasar-plugin.json`;
  - contracts (`Contracts/EssentialsQuasarUi.cs`): shared DTOs and operation names, compiled into the browser assembly.
- The editor is native HTML/Blazor components styled with Quasar's palette and control classes. Do not rebuild it in MudBlazor.
- Large config, profile and log bodies use the SDK upload path so they are not limited by the 64 KiB control request.
- UI pages include General, MOTD, Auto Commands, Sim Speed, Info Commands, Block Presets, Cleanup Presets, Discord, Permissions, Admin Tools, Homes, Migration/Import-Export, Servers/Shared Configs, Instructions.
- The built-in Quasar plugin config page remains as a fallback, but the custom UI is the primary admin experience.

---

## 7. Discord

- Quasar bot only. No webhooks.
- Server plugin filters and buffers log entries; Quasar posts to Discord channels.
- `/essentials` command with autocomplete and choices; destructive actions use confirmation buttons/modals.
- Discord role rules are part of the permission feature.
- Bot token/guild live in Quasar's Discord page.

See [Features.md](Features.md#discord) for the command set and limits.

---

## 8. Phases and estimates

| Phase | Scope | Days |
|---|---|---:|
| 0 | Preserve scheduler work; create merge branch; transplant core/scheduler; remove Torch; establish feature folders/registry | 8 |
| 1 | Shared config model + feature configs + `MagnetarConfig` wrapper + parity tests | 8 |
| 2 | Config migration: SE Torch/Magnetar, qm, old Torch Essentials, Senxs; `!ess admin importconfig`; archive/delete | 7 |
| 3 | Auto commands, voting, presets, conditions: StepDirector, structured steps, global dispatch, validation, automation scope, shell | 12 |
| 4 | Administration: Homes (with gaps), MOTD, backpacks, suit refill, info, Discord buffer, permissions | 12 |
| 5 | Grids: ShipFixer, PCU/ownership, entities, grids, teleport, blocks, cleanup, voxels | 18 |
| 6 | World: regions, safe zones, stations, GPS, economy | 6 |
| 7 | Tests: unit + integration rewrite + regression + import + permissions + review scripts + CI | 18 |
| 8 | UI: Quasar 1.7 browser assembly, native components, shared configs, migration/import-export, Homes/Permissions admin pages | 15 |
| 9 | Discord bot: commands, autocomplete, modals, log relay, permissions | 8 |
| 10 | Docs, migration guide, hub descriptors, release | 5 |

**Total:** about 117 developer-days (about 23 weeks solo; 14-16 weeks with parallel work). UI/native-component availability is the main schedule dependency.

---

## 9. Definition of done

- One `!ess` / `!ess admin` command set; no aliases or short forms.
- All features are in their own feature files/folders.
- Old configs import, validate, save, verify and archive/delete as specified.
- Server starts with no old plugin installed.
- Native Quasar UI is the primary admin experience.
- Discord bot commands work with autocomplete, modals and role permissions.
- Unit and integration tests pass; review-skill checks are available to forkers.
- Docs and migration guide are complete.
- Cluster remains side-work after the UI, not a v2.0 blocker.

---

## 10. Risks

- **UI dependency:** the native Quasar component migration may slip; the merge release waits for it.
- **Config model drift:** mitigate with the shared model, delegating wrapper and parity tests.
- **Large command reorganization:** every admin command moves under `!ess admin`; static tests enforce the rule.
- **Feature regressions during the move:** port feature-by-feature with tests, not a big-bang rewrite.
- **Permissions hook:** requires a Magnetar PluginSdk change; fallback is a Harmony patch, which is fragile.
- **Cluster scope:** do not let it delay the UI or v2.0.
- **Old Sens Essentials worktree:** now preserved as a WIP commit; finish it on its branch before copying code.
