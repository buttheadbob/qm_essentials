# Migrating to Essentials

This page is for servers that run Sens Essentials, the previous Essentials, or Senxs Utilities
and move to this plugin. Essentials has one command form, `!ess <command>` for players and
`!ess admin <command>` for Moderator and above, so the commands change as well as the config.

Torch is not supported. Essentials runs on Magnetar.

## Before you start

1. Stop the server and back up `UserData` (the old config files, `Essentials.Homes.xml`,
   `Essentials.KnownSteamIds.txt`, and the `SensEssentials` folder with its
   `SensEssentials.KnownSteamIds.txt` and `ExportedGrids`).
2. Install Essentials. Remove the old plugin in the same step: left installed next to it, Sens
   Essentials answers the same commands and Senxs Utilities posts every log entry to Discord a
   second time.

## What imports

On the first start with no `UserData/Essentials/Essentials.cfg`, Essentials looks for these
files in `UserData`:

| File | From | How it imports |
|---|---|---|
| `SensEssentials/SensEssentials.cfg` or `SensEssentials.cfg` | Sens Essentials | The whole config |
| `Essentials.cfg` | The previous Essentials | The whole config |
| `Senxs_UtilitiesConfig.cfg` | Senxs Utilities (copy it from the Torch instance's `Storage` folder) | Merged into the config: Discord log handlers and suit refill |

With one whole config present it is imported at once, and a Senxs Utilities file is then merged
into it. With two whole configs (Sens Essentials and the previous Essentials) nothing is
imported on its own, because the choice is yours. List what was found and pick one:

```
!ess admin importconfig
!ess admin importconfig check <path>
!ess admin importconfig apply <path>
```

`check` changes nothing and reports what would import and what would be skipped. `apply` saves
the new config, reads it back to verify it, applies it to the running server, and only then
archives the old file in `UserData/Essentials/Imported/<timestamp>/`. Set `ImportMode` to
`Delete` to remove it instead. Any error keeps the old file. The report is written to
`UserData/Essentials/Essentials.import-report.txt`.

`Essentials.Homes.xml` and `Essentials.KnownSteamIds.txt` move into `UserData/Essentials/` on
their own the first time the plugin starts.

Two files of Sens Essentials come over the same way, at every start, and only ever add to what
is already there:

- `SensEssentials/SensEssentials.KnownSteamIds.txt` is the list of players who have already been
  shown the message of the day. Without it every player would count as new and get the new-player
  message and URL. Its Steam ids are merged into `UserData/Essentials/Essentials.KnownSteamIds.txt`
  (the union of both lists; the file is created when it does not exist). The merged list is written
  to a temporary file and checked before it replaces the old one, and the Sens file is left as it is.
- `SensEssentials/ExportedGrids` is copied into `UserData/Essentials/ExportedGrids`, folders
  included, so `!ess admin grids import` finds the old exports. A file that is already in the new
  folder is never replaced, and the old folder is left as it is.

Both steps log what they did. After they ran once, a start finds nothing left to do.

### Which Sens Essentials file

Sens Essentials saves its config in two different shapes, and both import. The Torch build saves
`EssentialsConfig` with every option in it. The Magnetar build saves `MagnetarConfig`, which only
holds the options that differ from their default, names some of them differently (`Trigger` for
`CommandTrigger`, `BlockPresets` for `BlockLists`, `Url` for `URL`) and has no command permissions
at all. The import accepts either name for each option, tells you in the report which build the file
came from, and gives an option that is missing from a Magnetar file the Sens Essentials default (the
backpack limit is 1 there). A config that Quasar manages as a JSON document is not read; use the XML
file on the server.

`!ess admin configcheck` validates the config that is running, for example after you edit it.

## What does not import, and what to do

| Old setting | What happens |
|---|---|
| Discord webhook URLs (Sens Essentials and Senxs Utilities log handlers) | Webhooks are not supported. The handlers import switched off with an empty channel, whatever they were before, and the report names each handler that needs a channel. The levels (`Warn` and the others) and the logger filters are kept. Open the Discord tab of the Config tab in the Quasar page, set each handler's channel ID, then turn it on. |
| Senxs Utilities rate limit (messages per second) | The new limit is seconds between messages in one channel, because the Quasar bot posts and not webhooks. The report says so; set it in the config. |
| Senxs Utilities stack-trace size | Imported as the stack trace inline limit (0 to 2500). The imported handlers keep stack traces on. |
| How Discord logging differs from Sens Essentials | The Quasar bot posts, as plain text and not as embeds: every post starts with the server's name (so servers can share a channel) and the level and logger, and there are no level colours. Role and user pings are written at the top of the post, but Quasar sends every message with mentions off, so nobody is notified. Long entries are cut at the same limits (a stack trace longer than the stack trace inline limit, 2000 characters by default, is left out of the first message) and follow whole in up to three more messages instead of a `log.txt` attachment. The relay carries the log of every Magnetar plugin, as Sens Essentials does on Magnetar. Handlers you add in the editor start on, from Warning to Fatal, and post only once a channel is set. |
| Sens Essentials shared configs and `leavesharedconfig` | Replaced by named config profiles in the Quasar page, which can be applied to a server or a whole cluster automatically. |
| Command permissions | The player rules import, with their command paths changed to this plugin's (see "Command permission rules"). The enforcement switch is imported as it was, not guessed from the rules: a config with rules and the switch off stays off. Check the rules with `!ess admin permissions list`, and turn enforcement on or off with `!ess admin permissions on` and `off`. |

## Command permission rules

A Sens Essentials rule names a Torch command path such as `grids setowner`, and it covers that
command and everything below it. The same commands have other paths here (`admin setgridowner`), so
a rule copied as it was would stop matching, and a Deny rule would silently stop denying. The import
maps every rule to the new paths instead: each Sens command a rule covers becomes one rule for its
replacement, the most specific rule decides each command as it did in Sens (and Deny wins a tie),
and the report has one line per rule saying which commands it became. The paths follow the table
under "Command changes": `grids setowner` becomes `admin setgridowner`, `economy give` becomes
`admin econ give`, `vote cancel` becomes `admin vote cancel` and `w` becomes `msg`. The Sens rule
`admin` covers the Sens admin commands, so it becomes a rule for each of them (`admin stats`,
`admin runauto` and so on) and not a rule for all of `!ess admin`.

A rule whose command has no equivalent is not imported and is listed under Skipped: a Torch command
such as `stop` or `plugins`, a command of another plugin, `admin leavesharedconfig`, or a path longer
than any command. A rule with a `*` word after a path (`admin *`) matched nothing in Sens Essentials, so it is
not imported and the report says so; a rule of `*` alone stays `*`. An entry without a Steam ID did nothing in Sens Essentials, and so did a second entry with the
same Steam ID, so neither is imported.

What a rule does here:

- An Allow rule gives the player the command even when their rank is below the command's, as in
  Sens Essentials. The command runs for that one line with the player's own name, Steam ID and
  identity, and the rank that command needs, never more than Admin. Nothing else changes: the next
  line is checked again, and a command that needs Owner stays out of reach.
- A Deny rule always wins over an Allow rule of the same path, and the longer path wins over the
  shorter one.
- Owners and the console are never restricted. `!ess admin permissions ...` always works for
  Admins, so a bad rule can be removed.
- A command a rule denies is logged as `<player> was denied command '<command>' by a command permission
  rule`, at most once every ten seconds for the same player and command, and never with its arguments.
- A rule of `*` with Allow lends every command up to Admin, so the report warns about it. `!ess help`
  and `!help` are never restricted.
- A command that is reached through a command alias of the host is checked under the name that was
  typed, not the one it expands to, so rules written for `!ess` commands do not apply to an alias.

## Command changes

Every command that needs Moderator or higher is now under `!ess admin`. The player short
roots `!fixship` and `!stone` are kept; there are no other aliases or short roots. The
common ones:

| Before | Now |
|---|---|
| `!say` `!kick` `!ban` `!unban` `!tp` `!tpto` `!tphere` | `!ess admin say` `kick` `ban` `unban` `tp` `tpto` `tphere` |
| `!admin runauto`, `cancelauto`, `listauto`, `listrunningauto`, `cancelautobyindex` | `!ess admin runauto`, `cancelauto`, `listauto` (it lists the running ones too), `cancelautobyindex` |
| `!admin runpreset`, `runcleanup` | `!ess admin runpreset`, `runcleanup` |
| `!admin playercount`, `playerlist`, `setrank`, `reserve`, `unreserve`, `give`, `stats` | `!ess admin ...` with the same names |
| `!admin refill` | `!ess admin refill` |
| `!sutils refillSuit <steamId> [minutes]` | `!ess admin refillsuit <steamId> [minutes]` |
| `!motd` | `!ess motd` |
| `!w` | `!ess msg` |
| `!vote`, `!yes`, `!no`, `!vote list` | `!ess vote`, `!ess vote yes`, `!ess vote no`, `!ess vote list` |
| `!vote cancel`, `debug`, `reset` | `!ess admin vote cancel`, `debug`, `reset` |
| `!cleanup scan`, `list`, `delete`, `delete floatingobjects` | `!ess admin cleanup scan`, `list`, `delete`, `delete floatingobjects` |
| `!cleanup conditions` | `!ess admin cleanup help` |
| `!blocks on`, `off`, `remove`, `count` | `!ess admin blocks on`, `off`, `remove`, `count`, each followed by `type`, `subtype` or `general` (`remove` has no `general`) |
| `!entities find`, `stop`, `delete`, `kill`, `poweroff`, `poweron`, `eject` | `!ess admin entities ...` |
| `!entities refresh` | `!ess entities refresh` |
| `!grids export`, `import`, `ejectall`, `stopall`, `static large` | `!ess admin grids ...` |
| `!grids list` | `!ess grids list` |
| `!grids setowner <grid> <player>` | `!ess admin setgridowner <grid> <player or 0>` (the grid and everything attached to it by rotors, hinges and pistons; `admin transferowner` also takes the grids docked by connectors) |
| `!identity`, `!rep`, `!faction`, `!sandbox` | `!ess admin identity`, `rep`, `faction`, `sandbox` |
| `!voxels reset ...`, `!voxels cleanup ...` | `!ess admin voxels reset ...`, `cleanup ...` |
| `!economy top`, `check`, `pay` | `!ess econ top`, `check`, `pay` |
| `!economy give`, `take`, `set`, `reset` | `!ess admin econ give`, `take`, `set`, `reset` |
| `!fixship`, `!fixshipmod`, `!fixshipmodid <id>` | `!fixship` or `!ess fixship`; `!ess admin fixship`; `!ess admin fixship id <id>` |
| `!reload`, `!stone` | `!ess admin reload`; `!stone` or `!ess stone` |
| `!<name>` for a configured info command | `!ess info list` lists them, and `!ess info <name>` shows one. Sens Essentials answered the whole chat message with any characters; here the name is the first word after `!` and holds letters, digits, `-` and `_`. Reserved names and entries with no response are hidden. The import stores `!name` and the report names every command that cannot answer. |

The previous Essentials used the same `!ess` prefix, so only the admin commands move: `!ess kick`
becomes `!ess admin kick`, `!ess cleanup ...` becomes `!ess admin cleanup ...`, and so on for every
command that needs Moderator or higher. The complete list is in the [command reference](Commands.md).

Auto commands and presets keep working through the import. A step that runs a Sens Essentials
command line (for example `!say Restart in 5 minutes`, `!admin runpreset X` or
`!blocks off category power`) is rewritten to the new form (`!ess admin say Restart in 5 minutes`) and
the report lists each rewrite. A line that cannot run, because it is not a command Essentials
replaces or has no equivalent, is kept as it was and the report warns "will not run" with the reason.
`!ess admin configcheck` does not check the text of a step, so read the warnings once.

A Sens Essentials Sim Speed event keeps its settings: its Duration becomes `TriggerCount` (in
seconds), its Cooldown becomes `Interval`, and Enable Hysteresis and Recovery Ratio become
`HysteresisEnabled` and `HysteresisRatio`. A cooldown of zero becomes one second, the shortest
the once-a-second check can honour. A file that leaves Duration and Cooldown out gets the Sens
Essentials defaults, 5 seconds and 30 seconds. Its steps import with the command and are edited
on its **Auto Commands** card on the **Config** tab; the **Sim Speed** tab edits only the
heuristic fields.

A trigger that is not one of the known triggers imports as Disabled and the report says so. A time that
cannot be read is repaired where Sens Essentials ran with a value (a Scheduled command runs at
midnight, a Vote falls back to the vote length setting, a step delay becomes none) and is reported where
it could not run there either. The Senxs Utilities `AdminToolsEnable` is off when the file does not have it.

A Sens Essentials Vote event keeps its `Interval`, `TriggerCount` and `TriggerRatio` unchanged, and the
import report says so. The ratio is kept between 0 and 1 and the count at 0 or more, as Sens
Essentials does when it loads them. Essentials reads them as Sens Essentials does: the interval is how
long the vote lasts, the count the seconds before the same player can start another vote, and the
ratio the share of online players who must vote yes.

For a server that already ran the previous Essentials: a Vote command now lasts as long as its
`Interval` (blank still means `VoteDurationSeconds`), counts yes votes against the players online
instead of against the votes cast, and holds a player back for `TriggerCount` seconds. A `PlayerCount`
or `GridCount` command needs an `Interval` of at least `00:00:01` and checks the count that often. Times
are `HH:MM:SS` or `D:HH:MM:SS`, so `24:00:00` is 24 hours and not 24 days, and a time that cannot be
read stops its command or preset instead of becoming zero. See [Auto Commands](AutoCommands.md).

## Identity, faction and sandbox maintenance

`admin identity clean`, `purge` and `clear` now return a player to a brand-new state, as Sens
Essentials does, where Essentials removed the identity and left the grids without an owner:

- The grids the player mostly owns (the most blocks across the ship, with rotors, hinges and
  pistons counted as one ship) are deleted. Their blocks on a ship somebody else mostly owns go
  to that owner.
- Their offline character is removed, they leave their faction, and their GPS markers,
  reputation and credits are cleared.
- `clean` and `clear` keep the identity; `purge` removes it, together with its Steam ID link, so a
  returning player starts fresh.
- `clean` and `purge` need at least 1 day, never touch players who are online, and touch
  non-player identities only with `includeNpcs`. Every one of them still asks for the same command
  again to confirm, still skips players of the same or a higher rank, and keeps a ship that such a
  player owns blocks on.
- `admin faction remove` and the cleanup of empty factions kick the members (the founder last)
  and remove the faction's bank account. A faction counts a member only while the member's
  identity exists.
- `admin sandbox clean` also removes the offline character of each identity it removes, and gives
  the blocks of removed identities to the owner of the ship, or to nobody when no owner is left.

Other changes you may see: `admin econ take` reports the credits it really took, `admin econ give`
says how many accounts stopped at the largest balance, `admin econ reset` uses the starting balance
of the world, and `econ pay` refuses a payment the receiver cannot hold. Players are told on screen
when their balance changes. `!ess msg` and `!ess whis` show a red chat line from the sender's name,
and the console may send one as Server. `!ess motd` shows what the spawn message shows, including
the new user text and the server's own message when none is set. A URL that the game does not
whitelist opens through Steam's link filter.

## Going back

The old config is in `UserData/Essentials/Imported/<timestamp>/`. Stop the server, delete
`UserData/Essentials/Essentials.cfg`, copy the old file back to where the old plugin kept it, and
start the old plugin again.
