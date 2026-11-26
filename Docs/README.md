# Essentials Documentation

Documentation for the Essentials Magnetar server plugin for Space Engineers.

## Plans

- **[Essentials + Sens Essentials Merge Plan](Plans/EssentialsMerge/README.md)** —
  the plan for merging Sens Essentials into this plugin, including the
  `!ess` / `!ess admin` command split, shared config model, native Quasar UI,
  Discord bot, permissions and migration. Start with
  [Handover.md](Plans/EssentialsMerge/Handover.md) for the current state.

The pages below describe the current plugin. Where the merge plan
differs, the plan documents win.

## Contents

- **[Auto Commands](AutoCommands.md)** — timed, scheduled and triggered server
  command sequences: restart countdowns, cleanup passes, MOTD reminders, player
  votes and shell-script hooks.
- **[Chat Commands](Commands.md)** — reference for every `!ess …` command:
  auto-command/server control, voting, blocks, economy, ship fixer, and
  PCU/ownership.

## Configuration

All settings are edited in the Quasar web UI, generated from the plugin's
`PluginConfig` schema (`Shared/Config`). The tabs are:

| Tab | What it covers |
|---|---|
| **General** | Enable the plugin, matchmaking tags, grid-list output, stop-on-start, voxel deformation controls and combat region visibility. |
| **MOTD** | Connect messages and the Steam-overlay URL, with new-user variants. |
| **Cleanup** | Empty-backpack limit and grid look notifications. |
| **PCU Tools** | PCU transfer limit checking (BlockLimits integration). |
| **Ship Fixer** | `fixship` cooldown, confirmation window, transfer switch, safe spawn and projector behaviour. Pilots are always ejected. |
| **Auto Commands** | The auto-command list plus the restart/shutdown sequences and vote duration — see [Auto Commands](AutoCommands.md). |
| **Homes** | Player homes, cooldown, combat block, per-rank limits and admin commands. |
| **Info Commands** | Custom player commands with chat, center-screen notification, dialog and URL responses — see [Chat Commands](Commands.md#homes--info). |
| **Admin Tools** | Suit refill. |
| **Permissions** | Master switch and player, game-role and Discord-role command rules. |
| **Discord** | Log relay switch, rate limit, stack traces and channel handlers. |
| **Migration** | What to do with a legacy config after a verified import. |

The companion Quasar plugin adds an **Essentials** page (config editor, named
config profiles, homes admin and backup, log drain, migration and a command
console) and the `/essentials` Discord command.

![Config dialog example](ConfigDialogExample.png)

### Voxel deformation

The **General → Voxel Deformation** section has independent switches for missile
explosions, meteor impacts on grids, and grid collisions. All are off by default,
so vanilla deformation remains enabled. The switches suppress voxel cutouts while
leaving explosion damage, grid damage, and collision physics to the game. A hard
impact can therefore still damage or embed a grid; test collision protection with
your server's usual ships and speeds before enabling it broadly. Admins can also
change the switches in game, for example with `!ess admin voxels protect missiles on`,
and inspect them with `!ess admin voxels protect status`.
