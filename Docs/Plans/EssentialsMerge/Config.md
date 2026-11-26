# Config Model and Migration

## 1. Model architecture

The shared model is the single source of truth.

```
EssentialsConfig
  HomesConfig
  MotdConfig
  BackpacksConfig
  SuitRefillConfig
  AutoCommandsConfig
  VotingConfig
  PresetsConfig
  ConditionsConfig
  ShipFixerConfig
  PcuOwnershipConfig
  EntitiesConfig
  GridsConfig
  TeleportConfig
  BlocksConfig
  CleanupConfig
  VoxelsConfig
  RegionsConfig
  SafeZonesConfig
  StationsConfig
  GpsConfig
  EconomyConfig
  PermissionsConfig
  DiscordConfig
  MigrationConfig
```

- Each feature file defines its own `<Feature>Config` class with defaults and validation.
- `Features/Core/ConfigHost.cs` composes them in `EssentialsConfig`.
- Feature configs must stay free of game, PluginSdk and Quasar references so the browser UI can use them.
- `MagnetarConfig` is the PluginSdk wrapper for Magnetar's built-in plugin config page. Its flat `[Tab]`/`[Section]`/`[Option]` properties delegate to the shared feature configs; list/struct options map through small DTOs.
- The Quasar UI uses the shared feature configs directly. There is no third `SharedConfigValues` duplicate.
- A parity/round-trip test checks every option, default, enum and list.

If the `MagnetarConfig` wrapper becomes too large, generate it from feature config metadata. The parity test remains mandatory.

---

## 2. File paths

New layout:

```
UserData/Essentials/Essentials.cfg
UserData/Essentials/Essentials.KnownSteamIds.txt
UserData/Essentials/Essentials.Homes.xml
UserData/Essentials/Imported/<timestamp>/
UserData/Essentials/ExportedGrids/
```

The folder avoids collision with the old qm root-level `UserData/Essentials.cfg` and the Sens Essentials folder `UserData/SensEssentials/`.

Quasar shared configs:
- `{Quasar install}/Essentials/shared-configs.json`
- named configs, revisions, server assignments;
- profiles select which Essentials config a server or group follows.

---

## 3. First-run import

1. If `UserData/Essentials/Essentials.cfg` exists, load it normally. Do not auto-import.
2. If it does not exist, look for legacy configs:
   - `UserData/SensEssentials/SensEssentials.cfg` (Sens Essentials Magnetar);
   - `UserData/Essentials.cfg` (qm Essentials);
   - `UserData/SensEssentials.cfg` (copied Torch file);
   - manual path via `!ess admin importconfig`.
3. If exactly one source is found, convert it.
4. Validate the converted model.
5. If validation has errors, keep the legacy file and start with defaults/previous config. Log the report.
6. If valid, save the new config atomically, reload it into a fresh model and verify counts/important values.
7. Write `Essentials.import-report.txt`.
8. Archive the legacy file to `Imported/<timestamp>/`, or delete it if `ImportMode = Delete`.
9. If multiple sources exist, do not guess; report both and require an explicit `!ess admin importconfig` choice.
10. If the server follows a Quasar shared config, skip local auto-import and show the shared config status.

Manual commands:
- `!ess admin importconfig check <path>` — dry run.
- `!ess admin importconfig apply <path>` — confirmation, then import.
- `!ess admin configcheck` — validate the current config.

---

## 4. Source mapping

| Sens Essentials | New model |
|---|---|
| `AutoCommands` / `AutoCommandEntry` | `AutoCommandsConfig` |
| `BlockLists` / `BlockList` | `PresetsConfig.BlockPresets` |
| `CleanupPresets` | `PresetsConfig.CleanupPresets` |
| `InfoCommands` | `InfoCommandsConfig` |
| `Motd`, `NewUserMotd`, `MotdUrl`, `NewUserMotdUrl` | `MotdConfig` |
| `StopShipsOnStart` | `CoreConfig.StopShipsOnStart` |
| `UtilityShowPosition`, `MarkerShowPosition` | `GridsConfig` |
| `BackpackLimit` | `BackpacksConfig` |
| `PublicBalances` | `EconomyConfig` |
| `DiscordLoggingEnabled`, rate limit, stack trace | `DiscordConfig` |
| `DiscordLogHandlers` | `DiscordConfig.Handlers` (channel IDs, no webhooks) |
| `SuitRefill*`, `SuitResetRadiation` | `SuitRefillConfig` |
| `EnableCommandPermissions`, `PlayerPermissions` | `PermissionsConfig` |
| `SenxsUtilitiesImported` | migration marker, not a user option |

| qm Essentials | New model |
|---|---|
| `AutoCommands` | `AutoCommandsConfig` |
| `InfoCommands` | `InfoCommandsConfig` |
| `HomesEnabled`, `MaxHomesPerPlayer` | `HomesConfig` |
| `ShipFixer*` | `ShipFixerConfig` |
| `UseBlockLimitsPlugin` | `PcuOwnershipConfig` |
| `BackpackLimit` | `BackpacksConfig` |
| `CleanupLookNotices`, `CleanupLookReminderMinutes` | `CleanupConfig` |
| `Motd*`, `StopShipsOnStart` | `MotdConfig` / `CoreConfig` |
| `UtilityShowPosition`, `MarkerShowPosition`, `StoneCooldownInSeconds` | `GridsConfig` |
| `ProtectVoxelsFromMissiles/Meteors/GridCollisions` | `VoxelsConfig` |
| `RegionBarrierDistanceKm` | `RegionsConfig` |
| `CutGameTags` | dropped (dead option) |
| `Enabled` | `CoreConfig.Enabled` |

Old qm root commands are converted to `!ess` / `!ess admin` paths as in [Commands.md](Commands.md).

---

## 5. New and changed options

### Auto commands

Each `AutoCommand` has a stable `Id`, generated on import or first load when empty. Renaming a
command keeps its runs and schedule; deleting it cancels them. Timed runs measure the next start
from the last step, scheduled runs skip a day if the previous run is still going, and shell steps
run on a background waiter whose completion resumes the run on the game thread.

### Homes

| Option | Default | Meaning |
|---|---|---|
| `HomesEnabled` | true | Feature switch |
| `MaxHomesPerPlayer` | 3 | Fallback limit |
| `HomeRankLimits` | list | Promote level -> max homes |
| `HomeCooldownSeconds` | 60 | Teleport cooldown; 0 = off |
| `EnableHomeCombatBlock` | true | Enable combat restriction |
| `HomeCombatBlockSeconds` | 30 | Damage window |
| `HomeEnemyDistance` | 500 | Enemy proximity in metres |

Homes carry an `UpdatedUtc` timestamp and deletions are recorded as tombstones. Quasar's central
store merges server exports by timestamp and pushes the result to every connected server every
15 seconds; a server only applies records newer than its own copy and still enforces its per-rank
home limit.

### Ship fixer

| Option | Default | Meaning |
|---|---|---|
| `ShipFixerPlayerTransferEnabled` | true | Allow `!ess fixship transfer` |
| `ShipFixerAdminTransferEnabled` | true | Allow admin transfer |
| `ShipFixerTransferRequiresPcu` | true | Enforce PCU/block limits |
| `ShipFixerTransferForceEnabled` | false | Allow `forcetransfer` |
| `ShipFixerSpeedThresholdMps` | 5 | Above this, moving ships use safe search |
| `ShipFixerIncludeConnectorDocked` | false | Include connector-docked grids |
| `ShipFixerAlwaysRespawnInPlace` | false | Force exact position; warns about overlap |
| `ShipFixerSafeSearchRadius` | 750 | Safe search radius |
| `ShipFixerParallelPaste` | true | Parallel build vs game-thread build |
| `ShipFixerConfirmationSeconds` | 30 | Confirmation window |
| `ShipFixerCooldownSeconds` | 300 | Cooldown |
| Eject pilots | always | No option; refuse if a pilot cannot be ejected |

### Permissions

| Option | Default | Meaning |
|---|---|---|
| `EnableCommandPermissions` | false | Master switch; off until rules are configured |
| `PlayerPermissions` | empty | Per-player rules |
| `GameRolePermissions` | empty | Per-game-role rules |
| `DiscordRolePermissions` | empty | Per-Discord-role rules |

Rule fields: command path, `Allow`/`Deny`, scope `Game`/`Discord`/`Both`.

### Discord

| Option | Default | Meaning |
|---|---|---|
| `DiscordLoggingEnabled` | false | Master switch |
| `Handlers` | empty | Channel ID, levels, logger filters, pings |
| `OnlyWhenServerOnline` | false | Send only while a world is loaded |

No `WebhookUrl`. Bot token/guild live in Quasar's Discord page.

### Config migration

| Option | Default | Meaning |
|---|---|---|
| `ImportMode` | Archive | `Archive` or `Delete` the legacy file after a verified save |
| `SenxsImportAsked` | false | One-time prompt answered |
| `SenxsImportChoice` | Later | Import / Later / Never |

---

## 6. Validation

- Feature configs validate their own values.
- `!ess admin configcheck` reports:
  - auto-command names, intervals, triggers, steps, referenced commands;
  - preset names, items, conditions, parameters;
  - info names, reserved names, URLs;
  - Discord handlers, channel ids, levels, filters, pings;
  - Homes limits/cooldowns/combat values;
  - Ship fixer transfer/spawn values;
  - permission rules and wildcards;
  - import report state.
- Startup logs a summary of invalid settings; do not spam every tick.
- The Quasar UI shows the same validation later.

---

## 7. Parity and round-trip tests

- Every shared option exists in `MagnetarConfig` and vice versa.
- Defaults match.
- Enums match by name.
- Lists and nested structs round-trip.
- A config saved by `MagnetarConfig` reloads into the shared model unchanged.
- A shared model saved by the UI applies to the server unchanged.
- Unknown legacy elements are reported, not silently lost.
