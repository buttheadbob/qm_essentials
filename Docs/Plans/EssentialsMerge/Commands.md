# Command Namespace and Migration

**Status:** the `!ess` / `!ess admin` namespace migration is applied in the server code. The command scanner finds 190 commands and passes the admin-path rule. Permissions, config import and the Quasar companion surface are implemented; remaining gaps are listed in [Handover.md](Handover.md).

## 1. Rule

| Prefix | Audience | Permission |
|---|---|---|
| `!ess <command>` | Players | None / Scripter |
| `!ess admin <command>` | Admins | Moderator / SpaceMaster / Admin / Owner |

- A command requiring Moderator or higher **must** live under `!ess admin`.
- A command requiring None or Scripter **must** live under `!ess`.
- No aliases, legacy roots or short forms.
- `!ess admin` with no subcommand shows the admin overview.
- `!ess help` lists player commands; `!ess admin help` lists admin commands.
- A static test enforces the rule:
  - permission >= Moderator => path starts with `admin `;
  - path starts with `admin ` => permission >= Moderator.

The permission level itself does not change when a command moves under `admin`.

---

## 2. Player commands

### General
| Command | Permission | Purpose |
|---|---|---|
| `!ess` | None | Player command overview |
| `!ess help [command]` | None | Command help |
| `!ess motd` | None | Show MOTD |
| `!ess getsteamid <name\|steamId\|identityId> [online]` | None | Look up ids |
| `!ess listids` | None | Online players and Steam ids |
| `!ess listnames` | None | Names that differ |
| `!ess msg <player> <message>` | None | Private message |
| `!ess whis <player> <message>` | None | Private message alias |
| `!ess vote <name>` / `vote yes` / `vote no` / `vote list` | None | Player voting |
| `!ess home add\|del\|list\|goto` | None | Quick travel |
| `!ess info list` / `!ess info <name>` | None | Configured info commands |
| `!ess fixship [gridName]` | None | Fix a grid, ownership unchanged |
| `!ess fixship transfer [gridName]` | None | Fix and transfer ownership to caller; config-gated |
| `!ess econ top\|check\|pay` | None | Player economy |
| `!ess eco deposit\|withdraw` | None | Physical credits |
| `!ess grids list` | None | Grids owned by caller |
| `!ess entities refresh` | None | Resync entities for caller |
| `!ess pcu count` | None | PCU on looked-at group |
| `!ess claim` | None | Claim faction-shared grid |
| `!ess sellgrid <amount>` | None | Offer grid for sale |
| `!ess acceptgrid` / `!ess denygrid` | None | Grid sale workflow |
| `!ess rename <grid> <newName>` | None | Rename own/faction grid |
| `!ess convert` | None | Toggle ship/station outside gravity |
| `!ess gridtype [gridName]` | None | Report ship/station |
| `!ess stone [outputCount]` | None | Remove Stone ore |
| `!ess ez hide\|show\|delete <name\|all>` | None | GPS signals |
| `!ess isecon` | None | Report nearby economy stations |

---

## 3. Admin commands

### General
| Command | Permission | Purpose |
|---|---|---|
| `!ess admin` | Moderator | Admin overview |
| `!ess admin help [command]` | Moderator | Admin command help |
| `!ess admin say\|broadcast\|notify` | Admin | Chat/HUD announcements |
| `!ess admin save\|reload\|restart\|stop` | Admin | Server control |
| `!ess admin stats` | Admin | Runtime stats |
| `!ess admin playercount [count]` | Admin | Max players |
| `!ess admin playerlist` | Admin | Online players |
| `!ess admin setrank <player> <rank>` | Admin | Promote level |
| `!ess admin reserve\|unreserve <player>` | Admin | Reserved slots |
| `!ess admin give <player\|*> <type> <subtype> <qty>` | Admin | Give item |
| `!ess admin kick\|ban\|unban` | Moderator | Moderation |
| `!ess admin tp\|tpto\|tphere` | SpaceMaster | Teleport |
| `!ess admin mute\|unmute\|list mute` | Admin | Chat mute |
| `!ess admin updatename <player> <name>` | Admin | Rename identity |
| `!ess admin lastlogin <player>` | Admin | Last login |
| `!ess admin isnpc <player>` | Admin | NPC check |
| `!ess admin getfacid <tag>` | Admin | Faction id |
| `!ess admin worldpcu` | Admin | Total world PCU |
| `!ess admin refill <player> [minutes]` | Admin | Suit refill |
| `!ess admin permissions` | Admin | Show the permission switch and rule counts |
| `!ess admin permissions on\|off` | Admin | Turn enforcement on or off |
| `!ess admin permissions list` | Admin | List player, game-role and Discord-role rules |
| `!ess admin permissions check <player> <command>` | Admin | Explain one decision |
| `!ess admin importconfig` | Admin | List legacy configs |
| `!ess admin importconfig check\|apply [path]` | Admin | Dry-run or import a legacy config |
| `!ess admin configcheck` | Admin | Config validation |
| `!ess admin discord ...` | Admin | Discord test/status |
| `!ess admin fixship [gridName]` | Moderator | Admin fix |
| `!ess admin fixship id <gridId>` | Moderator | Fix by entity id |
| `!ess admin fixship transfer <player> [gridName]` | Admin | Fix and transfer |
| `!ess admin fixship forcetransfer <player> [gridName]` | Admin/Owner | Fix and transfer ignoring limits |
| `!ess admin homes list\|delete\|clear` | Admin | Homes administration |

### Automation
| Command | Permission | Purpose |
|---|---|---|
| `!ess admin runauto\|cancelauto\|listauto\|listrunningauto` | Admin | Auto commands |
| `!ess admin runpreset\|runcleanup` | Admin | Run a saved block or cleanup preset |
| `!ess admin presets` | Admin | List saved presets |
| `!ess admin cancelpreset <name>` | Admin | Cancel a running preset |
| `!ess admin cancelautobyindex <index>` | Admin | Cancel by index |
| `!ess admin vote cancel\|debug\|reset` | Admin | Vote administration |

### Grids
| Command | Permission | Purpose |
|---|---|---|
| `!ess admin cleanup scan\|list\|delete\|help\|conditions` | Admin | Cleanup |
| `!ess admin blocks on\|off\|remove\|count` | Admin | Blocks |
| `!ess admin entities find\|stop\|delete\|kill\|poweroff\|poweron\|eject` | SpaceMaster/Admin | Entities |
| `!ess admin grids export\|import\|ejectall\|stopall\|static large` | SpaceMaster/Admin | Grids |
| `!ess admin pcu checkowner\|checkauthor` | Moderator | Ownership/PCU reports |
| `!ess admin transfer\|forcetransfer\|transferpcu\|forcetransferpcu\|transferowner\|transfernobody\|transferpcunobody\|transferownernobody` | SpaceMaster | PCU/ownership transfer |
| `!ess admin protect\|unprotect` | SpaceMaster | Grid protection |
| `!ess admin makeship\|makestation\|rename` | Admin | Grid conversion/rename |

### World
| Command | Permission | Purpose |
|---|---|---|
| `!ess admin voxels protect\|reset\|cleanup` | Admin | Voxels |
| `!ess admin identity clean\|purge\|clear` | SpaceMaster/Admin | Identities |
| `!ess admin faction clean\|remove\|info` | Admin | Factions |
| `!ess admin rep wipe` | Admin | Reputation |
| `!ess admin sandbox clean` | SpaceMaster | Sandbox |
| `!ess admin region sphere\|box\|list\|inspect\|rules\|skin\|delete` | Admin | Combat regions |
| `!ess admin zone add\|remove` | Admin | Safe zone membership |
| `!ess admin place station` | Admin | NPC economy station |
| `!ess admin fixallstations\|fixstation` | Admin | Duplicate station cleanup |
| `!ess admin sywavefix` | Admin | Economy station report |
| `!ess admin econ give\|take\|set\|reset\|sync\|debug\|resetbalances\|resetplayers\|resetfactions\|resetplayer\|resetfac` | Admin | Economy administration |
| `!ess admin eco ...` | Admin | Economy aliases (admin subset) |

---

## 4. Old-to-new mapping

### qm Essentials
| Old | New |
|---|---|
| `!ess fixshipmod` / `!fixshipmod` | `!ess admin fixship` |
| `!ess fixshipmodid` / `!fixshipmodid` | `!ess admin fixship id <gridId>` |
| `!ess cleanup …` | `!ess admin cleanup …` |
| `!ess blocks …` | `!ess admin blocks …` |
| `!ess entities find/stop/delete/kill/poweroff/poweron/eject` | `!ess admin entities …` |
| `!ess entities refresh` | `!ess entities refresh` |
| `!ess grids export/import/ejectall/stopall/static large` | `!ess admin grids …` |
| `!ess grids list` | `!ess grids list` |
| `!ess pcu checkowner/checkauthor` | `!ess admin pcu …` |
| `!ess pcu count` | `!ess pcu count` |
| `!ess transfer/forcetransfer/transferpcu/...` | `!ess admin transfer/...` |
| `!ess protect/unprotect` | `!ess admin protect/unprotect` |
| `!ess voxels …` | `!ess admin voxels …` |
| `!ess identity …` | `!ess admin identity …` |
| `!ess faction …` | `!ess admin faction …` |
| `!ess rep wipe` | `!ess admin rep wipe` |
| `!ess sandbox clean` | `!ess admin sandbox clean` |
| `!ess region …` | `!ess admin region …` |
| `!ess zone …` | `!ess admin zone …` |
| `!ess place station` | `!ess admin place station` |
| `!ess fixallstations/fixstation` | `!ess admin fixallstations/fixstation` |
| `!ess sywavefix` | `!ess admin sywavefix` |
| `!ess econ give/take/set/reset/sync/debug/...` | `!ess admin econ …` |
| `!ess econ top/check/pay` | unchanged |
| `!ess vote cancel/debug/reset` | `!ess admin vote …` |
| `!ess say/broadcast/notify/save/reload/restart/stop` | `!ess admin …` |
| `!ess stats/playerlist/playercount/setrank/reserve/give` | `!ess admin …` |
| `!ess kick/ban/unban` | `!ess admin …` |
| `!ess tp/tpto/tphere` | `!ess admin …` |
| `!ess mute/unmute/list mute` | `!ess admin …` |
| `!ess runauto/cancelauto/listauto` | `!ess admin …` |
| `!ess admin …` | unchanged |

### Sens Essentials / Torch Essentials
| Old | New |
|---|---|
| `!say` / `!broadcast` / `!notify` | `!ess admin …` |
| `!kick` / `!ban` / `!unban` | `!ess admin …` |
| `!tp` / `!tpto` / `!tphere` | `!ess admin …` |
| `!motd` | `!ess motd` |
| `!w` | `!ess msg` |
| `!vote` / `!yes` / `!no` | `!ess vote …` |
| `!cleanup …` | `!ess admin cleanup …` |
| `!blocks …` | `!ess admin blocks …` |
| `!entities find/stop/delete/kill/poweroff/poweron/eject` | `!ess admin entities …` |
| `!entities refresh` | `!ess entities refresh` |
| `!grids export/import/ejectall/stopall/static large` | `!ess admin grids …` |
| `!grids list` | `!ess grids list` |
| `!voxels …` | `!ess admin voxels …` |
| `!identity` / `!rep` / `!faction` / `!sandbox` | `!ess admin …` |
| `!admin …` | `!ess admin …` |
| `!economy give/take/set/reset/...` | `!ess admin econ …` |
| `!economy top/check/pay` | `!ess econ …` |
| `!info <name>` | `!ess info <name>` |
| `!sutils refillSuit` | `!ess admin refill` |
| `!fixshipmod` | `!ess admin fixship` |
| `!fixshipmodid` | `!ess admin fixship id <gridId>` |

---

## 5. Converter rules

- Every command line is rewritten to the player or admin path.
- Structured auto-command actions are preferred over command strings:
  - `say`/`broadcast` -> `Announce`;
  - `notify` -> `Notify`;
  - `save`/`reload`/`restart`/`stop` -> structured actions;
  - `admin runauto` -> `RunAuto`.
- Unknown commands are preserved with a warning.
- Old admin commands are rewritten under `!ess admin`.
- `!yes`/`!no` become `!ess vote yes`/`!ess vote no`.
- No aliases are generated.

---

## 6. Static checks

Add to the test suite:
1. Every `[Command]` path with permission Moderator+ starts with `admin `.
2. Every path starting with `admin ` requires Moderator+.
3. Every command appears in `Docs/Commands.md` (or a generated command reference).
4. Every command has at least one permission test.
5. Every feature has at least one integration test.
