# Feature Merge Scope

Each feature is owned by one feature file or, for large features, a small set of partial-class files in the same feature folder. Features are grouped by domain.

---

## 1. Feature status

| Feature | Source | Current status | Merge action | Tests |
|---|---|---|---|---|
| Auto commands | qm + SE scheduler | qm works; SE has StepDirector, validation, sim-speed/vote hardening | Port SE scheduler, keep qm structured actions, add global command dispatch and automation scope | Unit + integration |
| Voting | qm + SE | Both work; SE has per-command duration/cooldown/basis | Merge into AutoCommands feature or separate Voting feature | Unit + integration |
| Presets | SE | Works | Port block/cleanup presets and runner | Unit + integration |
| Conditions | SE | Works; reflection per grid | Port, compile delegates, mechanical groups, on-demand traversal | Unit + integration |
| MOTD | SE | SE works; qm only has `!ess motd` | Port join/first-join/URL/known IDs | Unit + integration |
| Backpacks | SE | SE works; qm config only | Port per-player limit, saved bags, 30 s deletion | Unit + integration |
| Stop ships on start | SE | SE works; qm config only | Port | Integration |
| Suit refill | SE | SE works | Port admins/everyone/timed/radiation | Unit + integration |
| Homes | qm | Works + tests; gaps | Keep, finish cooldown/combat/rank/admin/Quasar sync | Unit + integration |
| Ship fixer | qm + Orion | qm works; Orion has better spawn logic | Keep qm feature, port Orion spawn/eject logic, separate ownership transfer command | Unit + integration |
| PCU/ownership | qm | Works; limits partly tested | Keep; fix limits/validation | Unit + integration |
| Entities/grids/teleport | qm + SE | qm broad; specific algorithms weak | Keep qm surface, fix teleport/power/delete/eject/static | Integration |
| Regions | qm | Works; unit tests | Keep, modularize | Unit + integration |
| Safe zones/stations/GPS | qm | Works; integration tests | Keep, modularize | Integration |
| Economy | qm + SE | qm broad; SE validation/public balances | Keep qm, add SE validation | Unit + integration |
| Blocks/cleanup | qm + SE | qm works; SE has conditions/presets/count | Port SE conditions/presets/count and group matching | Unit + integration |
| Voxels | qm + SE | qm works; SE has deleteStorage/GPS formats | Merge | Unit + integration |
| Command permissions | SE | Per-player rules only; no roles; Magnetar hook missing | Add role rules, Discord roles, Magnetar hook, commands | Unit + integration |
| Discord | SE | Webhook-based; no bot | Replace with Quasar bot only; no webhooks | Unit + UI + manual |
| Config migration | Both | None | Build importer for all formats | Unit + integration |
| Cluster | qm | Alpha/Linux-only | After UI; side-work | Manual |

---

## 2. Feature details

### 2.1 Auto commands, voting, presets, conditions

**Scheduler:** use the Sens Essentials `fix/cancel-reentrancy` worktree (`StepDirector`, `WorldSession`, `LocalClock`) and its 42 tests. It already provides:
- one game-thread queue for auto commands and presets;
- exact run counting, cancellation and reentrancy protection;
- no tasks/timers for waits;
- timed/scheduled runs never overlap;
- queued work cannot run in the next world.

**Step model:** extend `StepDirector`’s step tuple to qm’s structured actions:
- `Command` — dispatch to any registered Magnetar command, not only Essentials;
- `Announce`, `Notify`, `Save`, `ReloadConfig`, `Restart`, `Stop`, `RunAuto`, `RunPreset`, `RunCleanup`, `None`;
- `Color`, `NotifyFont`, `NotifyDurationMs`;
- `ShellScript`, `ShellTimeoutSeconds`;
- `Delay`, `Enabled`, `Comment`, `ContinueOnError`.

**Validation:** keep Sens Essentials’ checks:
- time format and minimum interval;
- scheduled time below 24:00:00;
- sim-speed comparer not Equal;
- vote duration/cooldown/ratio;
- duplicate names;
- step action validity.

**Automation scope:** destructive commands run without interactive confirmation when started by an auto command or preset, with a log entry. Interactive commands still confirm.

**Voting:** player-only, per-command duration, per-player cooldown, basis `VotesCast` or `OnlinePlayers`, countdown, cancel/reset/debug. Admin vote commands move to `!ess admin vote …`.

**Presets:** block and cleanup presets with validation, per-item/target delays, `ApplyToAll`, floating objects. Commands `!ess admin runpreset` / `!ess admin runcleanup`.

**Conditions:** compiled delegates, prepared parameters, regex timeouts. Mechanical groups via on-demand `GetGroup` traversal; do not iterate cached `.Groups` collections. Group-aware semantics:
- name/grid type on the main grid;
- block/PCU totals;
- “has” = any part, “no” = no part;
- pilot safety;
- dead players excluded;
- powered-grid distance excludes the own group;
- unknown block names abort safely.

### 2.2 MOTD, backpacks, stop ships, suit refill

Port Sens Essentials:
- MOTD on first spawn, first-join variants, `%player%`, URL in Steam overlay, dialog/chat fallback, known Steam ID file;
- backpack limit per player, saved bags, 30 s deletion, -1/0 semantics;
- stop ships on start;
- suit refill for admins/everyone/timed, radiation handling;
- `!ess admin refill`.

### 2.3 Homes — quick travel

Homes are player teleport bookmarks, not respawn points:
- `!ess home add|del|list|goto`;
- per-Steam-ID store, max homes, enable switch, seat restriction, restart persistence;
- optional cluster shared storage is experimental.

Finish the gaps:
- **Cooldown:** `HomeCooldownSeconds` (default 60, 0 = off); admin bypass.
- **Combat restriction (optional, admin-set):** `EnableHomeCombatBlock`, `HomeCombatBlockSeconds` (default 30), `HomeEnemyDistance` (default 500 m); both checks can be disabled independently; applies to `goto`.
- **Per-rank limits:** `HomeRankLimits` (promote level -> max homes); `MaxHomesPerPlayer` fallback; Owner unlimited.
- **Admin commands:** `!ess admin homes list|delete|clear`; UI later.
- **Cross-server sync:** Quasar central store (confirmed). `IHomeStore` abstraction with local XML now and Quasar-backed store in the UI phase; works across Quasar-managed servers, not only clusters.

### 2.4 Ship fixer

Base `!ess fixship [gridName]` preserves ownership, PCU and block limits. Players must own the grid or have faction access.

Ownership transfer is a separate action:
- `!ess fixship transfer [gridName]` — player transfer to self, config-gated, PCU/block limits checked.
- `!ess admin fixship [gridName]` — admin fix, ownership unchanged.
- `!ess admin fixship id <gridId>` — fix by entity id.
- `!ess admin fixship transfer <player> [gridName]` — admin transfer.
- `!ess admin fixship forcetransfer <player> [gridName]` — admin transfer ignoring limits, config-gated.

Transfer rules:
- `ShipFixerPlayerTransferEnabled` (default true);
- `ShipFixerAdminTransferEnabled` (default true);
- `ShipFixerTransferRequiresPcu` (default true);
- `ShipFixerTransferForceEnabled` (default false);
- if the PCU/block check fails, refuse the whole command; do not fix without transfer;
- transfer uses the game’s ownership/PCU APIs.

Spawn rules (admin configurable):
- grid on voxel/planet: **exact original position**;
- station/static: **exact original position**;
- `ShipFixerAlwaysRespawnInPlace`: **exact original position**, even moving; warn about overlap;
- speed <= `ShipFixerSpeedThresholdMps` (default 5): **exact**;
- speed > threshold: **safe search** near original;
- safe search failure: refuse, or near admin if enabled; never force original for a moving ship;
- `ShipFixerIncludeConnectorDocked` (default false);
- `ShipFixerSafeSearchRadius` (default 750);
- `ShipFixerParallelPaste` (default true);
- **eject pilots always**; if a pilot cannot be ejected, refuse.

No backup/hangar/restore in v2.0.

Orion review notes:
- Orion uses mechanical groups, speed-based exact vs safe search, `IsGridGroupOnVoxels`, `fix2me`, and MatrixSpawner async/parallel build. qm lacks these.
- UD_ShipFixer adds player hangar/backups, enemy/safezone/MES checks, PCU checks and cross-server notifications; not carried over now.
- Port the spawn/location algorithm, not the MatrixSpawner/Orion dependency.

### 2.5 PCU/ownership vs entities/grids/teleport

Not duplicates:
- **Entities/grids** = inspection and maintenance (find, refresh, stop, delete, kill, power, eject, list, export/import, static).
- **PCU/ownership** = ownership and PCU accounting (check owner/author, PCU count, claim, sell/accept/deny, rename, transfer PCU/ownership/nobody).

Keep qm’s broad command surface; fix specific algorithms:
- teleport: group-aware, pilots stay seated, connector-docked option, ambiguous names refused;
- `entities poweroff/poweron`: mechanical group, every block that produces electricity, connector option;
- `entities delete`: eject pilots, refuse characters/blocks/voxels;
- `entities kill`: reach offline seated characters;
- `entities eject all`: snapshot before enumerating;
- `grids static large`: clear speed before conversion;
- export/import: path safety and messages.

### 2.6 Regions

Combat regions are admin-defined spheres/boxes:
- rules `firing`, `incoming`, `peace`, `none`;
- HUD warnings within 2 km, entry/exit notices;
- MagnetarMod draws local border surfaces;
- stored per world in `Storage/Essentials/Regions.xml`;
- vanilla bullets/missiles only; no collisions/warheads/WeaponCore;
- standalone only; cluster inactive.

Commands: `!ess admin region sphere|box|list|inspect|rules|skin|delete`.

### 2.7 Safe zones, stations, GPS

- `!ess admin zone add|remove` — edit membership of the nearest safe zone (500 m).
- `!ess admin place station` — register an NPC economy station at the caller position.
- `!ess admin fixallstations|fixstation` — delete duplicate station grids after confirmation.
- `!ess admin sywavefix` / `!ess isecon` — report registered economy stations.
- `!ess ez hide|show|delete` — bulk GPS signal management (player command).

### 2.8 Economy

Keep qm’s broad feature:
- `!ess econ give/take/set/reset/top/check/pay`;
- faction wallets via `eco`;
- physical `SpaceCredit` deposit/withdraw;
- balance resets, sync and debug.

Add Sens Essentials validation:
- positive amounts;
- upper bound at `long.MaxValue`;
- take reports actual amount;
- reset uses world starting balance;
- public/private balances;
- notifications.

Admin economy commands move under `!ess admin econ`; player `top/check/pay/deposit/withdraw` stay under `!ess econ`/`!ess eco`.

### 2.9 Blocks and cleanup

Blocks:
- `!ess admin blocks on|off|remove|count`;
- selectors `type|subtype|general`;
- cleanup conditions limit affected grids;
- known-block validation;
- physics-safe removal;
- categories cover modded power producers and all production/weapon blocks.

Cleanup:
- `!ess admin cleanup scan|list|delete|help|conditions`;
- conditions: name, blocks, PCU, grid type, owner type, power, planet, player distance, center distance, block type/subtype, pilot;
- mechanical groups, group-aware matching;
- floating objects;
- presets and look notifications;
- `delete all` explicit; empty delete refused.

### 2.10 Voxels

Keep qm protection switches and resets. Add:
- `deleteStorage` for asteroid cleanup;
- GPS/colon coordinate formats;
- asteroid cleanup semantics;
- chat/mission-screen notice now; MagnetarMod voxel-reset packet later.

### 2.11 Command permissions and roles

Sens Essentials currently has per-player rules only. Role rules are new. The old Torch Essentials `!pr` rank system was removed; Quasar web RBAC is separate.

Subjects:
- Player (Steam ID/identity ID);
- Game role (`None`, `Scripter`, `Moderator`, `SpaceMaster`, `Admin`, `Owner`);
- Discord role (role ID).

Rules: command path, `Allow`/`Deny`, scope `Game`/`Discord`/`Both`.

Precedence:
1. Player rules.
2. Discord role rules (Discord commands).
3. Game role rules (in-game commands).
4. Built-in command permission.

Most specific command path wins; Deny wins ties. Multiple Discord roles: any Deny wins; otherwise any Allow; otherwise continue. Console/Owner bypass. `Allow *` warns.

Enforcement:
- in-game: Magnetar pre-command hook for all registered commands;
- Discord: Quasar UI plugin checks member roles;
- Quasar web UI: Quasar RBAC remains separate.

Commands until the UI:
- `!ess admin permissions enable|disable`;
- `!ess admin permissions add player|gamerole|discordrole ...`;
- `!ess admin permissions remove ...`;
- `!ess admin permissions list [subject]`;
- `!ess admin permissions check <player> <command>`.

### 2.12 Discord

No webhooks. Quasar bot only.

Server:
- filters/buffers log entries;
- exposes them to Quasar;
- never posts to Discord.

Quasar UI:
- posts to channels;
- hosts `/essentials` commands with autocomplete, choices, buttons and modals;
- checks Discord role permissions;
- bot token/guild in Quasar's Discord page.

Command set (≤25 subcommands):
`status`, `players`, `logs`, `runauto`, `runpreset`, `runcleanup`, `say`, `save`, `config`, `mute`, `unmute`.

Dynamic values use autocomplete: servers, auto-command names, preset names, player names, logger names. Destructive actions confirm. Large results are files; long lists paginate.

### 2.13 Config migration

Import:
- Sens Essentials Magnetar (`<MagnetarConfig>`);
- Sens Essentials Torch (`<EssentialsConfig>`, manual upload);
- qm Essentials (`<PluginConfig>`);
- old Torch Essentials;
- Senxs Utilities (one-time prompt).

Flow:
1. Detect on first run when the new config is missing.
2. Convert, validate, save atomically, reload/verify.
3. Write report.
4. Archive or delete legacy file.
5. If errors, keep legacy and start with defaults/previous config.
6. If multiple sources, require an explicit choice.

Manual commands: `!ess admin importconfig check|apply <path>`.
Later UI: Migration tab with upload, dry run, apply and rollback.

### 2.14 Cluster

After the UI, alpha/Linux-only side-work. Not part of v2.0 acceptance. Keep code isolated and disabled by default.

---

## 3. Feature registry

`Features/Core/FeatureRegistry.cs` lists features in startup order. Each feature implements:

```csharp
interface IFeature
{
    void Init();
    void Update();
    void Dispose();
}
```

`Plugin.cs` forwards to the registry only. Each feature contributes its own command module; multiple modules share the `ess` root.

---

## 4. Feature file checklist

For every feature:
- config class with defaults and validation;
- service/runtime;
- player and admin command paths as applicable;
- events/patches;
- registration;
- tests (unit and integration);
- docs page;
- review checklist.
