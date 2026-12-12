# Docker end-to-end suite

This suite runs Essentials on a real, headless Space Engineers Dedicated Server in Docker and checks
what the commands do to a world, through the doors an administrator has: Quasar's HTTP API, the server
console, and the Essentials page of Quasar in a headless browser (Playwright and axe). It complements
the unit tests; it does not replace a look at the plugin on a test server.

**Status: this harness has not been run by its author.** Everything below was written from the
sources of Quasar, Magnetar and Essentials, and checked only by static tools. Expect the first real
run to find mistakes in the harness itself; the checklist at the end names what it will test, and
"What rests on a guess" lists what was assumed.

## What it never does

Nothing here automates gameplay or drives a game client: there is no game client of any kind, no
simulated keyboard or mouse for a game, and no fake player that connects or acts like a human. What is
used instead:

- a headless Dedicated Server, started and supervised by Quasar, with Magnetar loading the plugins;
- grids spawned from blueprints, NPC identities, factions and bank accounts, created through server
  APIs by the helper plugin (`tests/docker/helper`);
- commands run as the server console through Quasar's `chat.command.run` or Essentials'
  `commands.run` operation (both with Owner rights);
- `!e2e as <identity> <level> <command>`, which hands a made-up caller (plain data: a fake Steam id,
  no character, nothing connects) to the command dispatcher inside the server;
- one headless Chromium **inside the runner container**, which opens the Essentials page of Quasar
  (`http://127.0.0.1:8080/essentials-test`) like an administrator's browser and clicks and types on
  that web page only. It opens no window on your desktop, takes no focus and sends nothing to your
  keyboard or mouse.

## What you need

Docker with Linux containers and the compose plugin. On Windows that is Docker Desktop in Linux
container mode; on Linux, Docker Engine. Nothing else is installed on the host: not .NET, not
Python, not SteamCMD, not a browser. The scripts check `docker version` and `docker compose version`
and stop with a pointer to https://docs.docker.com/get-docker/ when something is missing.

## Run it

```powershell
./tests/docker/run.ps1                       # Windows
./tests/docker/run.ps1 -Filter 'economy'     # only tests whose name matches (pytest -k)
./tests/docker/run.ps1 -NoUi                 # skip the browser tests (pytest -m "not ui")
./tests/docker/run.ps1 -Update               # install or update the Dedicated Server first
./tests/docker/run.ps1 -KeepData             # keep the world and data of the previous run
./tests/docker/run.ps1 -NoPull               # build from what is installed (offline use)
```

```sh
bash tests/docker/run.sh                     # Linux and macOS
bash tests/docker/run.sh --filter economy
bash tests/docker/run.sh --no-ui
bash tests/docker/run.sh --update
bash tests/docker/run.sh --keep-data
bash tests/docker/run.sh --no-pull
```

A run builds the images (fetching the newest Quasar and Magnetar, see below), removes the data volume
(unless `-KeepData`), fills the volumes (`e2e-prepare`), starts Quasar and the runner with
`docker compose up --abort-on-container-exit --exit-code-from tests`, copies the logs and
`docker compose down -t 180`. The script's exit code is the runner's. Logs and results are written to
`artifacts/e2e` (git-ignored):

| File | Content |
|---|---|
| `junit.xml` | pytest results |
| `prepare.log` | versions, SteamCMD, the world that was chosen, the compile check, seeding |
| `quasar-container.log`, `tests-container.log` | the containers' output |
| `logs/` | Quasar's logs, Magnetar's `info_*.log`, the Dedicated Server's logs, `supervisor-state.json` |
| `ui/` | per browser test: screenshots (`*.png`) and the full axe report of each state (`*.axe.json`) |

Nothing is published to the host: the runner container shares the Quasar container's network and
talks to it on its own loopback, where Quasar's trusted-network sign-in applies.

## Always the latest Quasar and Magnetar

The suite is meant to find breakage against what is published now, so a run **always tests the newest
Quasar and Magnetar**, whatever you have installed locally:

- the Quasar and Magnetar images are built from `ghcr.io/cometworks/quasar:latest` and
  `ghcr.io/cometworks/magnetar:latest`, and the run scripts build with `docker compose build --pull`,
  so the tags are fetched on every run (a local image that was never pulled does not hide a newer one);
- the Essentials Quasar plugin is compiled against the **Quasar source**, not against a DLL of the
  image: the Dockerfile has a build stage that does `git clone --depth 1
  https://github.com/CometWorks/quasar` (branch or tag `QUASAR_REF`, `main` by default) and builds
  the plugin with the `QuasarPluginAbstractionsProject` and `QuasarUiAbstractionsProject`
  MSBuild properties pointing at those projects in that clone, so it always compiles
  against the current contract.
  **The first run, and every run that pulls, clones from GitHub.** The run scripts pass a new
  `SOURCE_STAMP` each time so Docker does not reuse an old clone;
- Magnetar's `PluginSdk.dll` comes from the Magnetar image's install tree
  (`/opt/magnetar/Libraries/MagnetarInterim`), so Magnetar's source is not needed; Magnetar compiles
  the Essentials and helper sources itself when the server starts;
- the Quasar version that the plugin's manifest asks for (`quasar-plugin.json`: `quasarVersion`,
  `>=1.7.0`) is checked against the image's version (read from `Quasar.deps.json`) during the build,
  and the build stops with `the Quasar image is X but Essentials needs Quasar >= Y` when it is older.
  A source version that differs from the image's only produces a warning;
- the code under test is **your working copy**: the Essentials sources (`ServerPlugin`, `Shared`,
  `QuasarPlugin`, `Contracts`) and the helper are copied into the image from the checkout. Only the
  dependencies are fetched fresh.

To pin a version (to reproduce a failure, or to test an older release), set the environment variable
before the run script, and the image is built from it:

```sh
QUASAR_VERSION=1.7.0.4 MAGNETAR_VERSION=2.4.3.11 QUASAR_REF=v1.7.0.4 bash tests/docker/run.sh
```
```powershell
$env:QUASAR_VERSION = '1.7.0.4'; $env:MAGNETAR_VERSION = '2.4.3.11'; $env:QUASAR_REF = 'v1.7.0.4'
./tests/docker/run.ps1
```

`prepare.log` starts with the Quasar and Magnetar versions of the run, and the build output names the
Quasar source commit that was cloned. The Dedicated Server itself is whatever Steam serves;
`-Update` / `--update` moves it, and without that flag an installed one is used as it is. Use
`-NoPull` / `--no-pull` to build from what is installed (no pull, no new clone), for example offline.

## What the first run downloads

All of it is public and anonymous. Nothing needs a login, a token or a maintainer-private image.

| What | From | Size |
|---|---|---|
| The Space Engineers Dedicated Server, app 298740, by SteamCMD, into a volume | Steam | about 8 GB |
| Images: Quasar (the .NET 10 SDK image plus Quasar) and Magnetar, `debian:bookworm-slim` (for the clone), `node:22-bookworm-slim` (for axe-core) | `ghcr.io/cometworks/quasar`, `ghcr.io/cometworks/magnetar`, Docker Hub | large |
| The Playwright image `mcr.microsoft.com/playwright/python:v1.64.1-noble` (Chromium and its libraries) | Microsoft's container registry | large |
| The Quasar source (depth 1 clone, `QUASAR_REF`) | GitHub (`CometWorks/quasar`) | small |
| NuGet packages for the Essentials Quasar plugin (Discord.Net, ASP.NET Core components) at image build, and for the compile check of the Essentials server plugin (Harmony, Mono.Cecil) when the data is prepared | nuget.org | small |
| `pytest` and `playwright` (pip), `axe-core` (npm), at image build | PyPI, npm | small |
| SteamCMD's own update, on its first run | Steam | small |
| MagnetarHub's plugin list and Magnetar's own compatibility plugins, when the server starts | GitHub (`CometWorks`) | small |

The Playwright version is pinned in `tests/e2e/Dockerfile` (`PLAYWRIGHT_VERSION`, also a variable of
the compose file) and is the version of both the image and the `playwright` package, which must be
the same: the image carries the browsers that exact version drives. **1.64.1** was picked because
PyPI lists it (uploaded 2026-10-22, requires Python 3.10 or newer) and Microsoft's registry lists the
tag `v1.64.1-noble`; newer releases existed when it was written (1.65.x), but were less than two
weeks old. `AXE_CORE_VERSION` (npm, default 4.10.2) is the axe-core whose `axe.min.js` is injected
into the page; it knows the `wcag22aa` tag. Pin others with `PLAYWRIGHT_VERSION` and
`AXE_CORE_VERSION` in the environment.

What is deliberately **not** downloaded or sent:

- Magnetar's release check is pointed at an address nothing listens on
  (`QUASAR_MAGNETAR_RELEASE_API_URL`), so Quasar keeps the Magnetar that came with the image;
- Quasar's updater is off (`QUASAR_UPDATES_ENABLED=false`, set by the image);
- the Dedicated Server update on launch is `Skip`;
- the MagnetarMod companion mod is not loaded (`disableImplicitMagnetarModLoad` in the server
  definition), so the Steam Workshop is not used;
- telemetry consent is never accepted: with no decision stored Quasar starts Magnetar with
  `-consent deny`, and `DOTNET_CLI_TELEMETRY_OPTOUT` is set in the images.

## The world

The server runs one world, `e2e`, copied from a template that the Dedicated Server itself ships in
`Content/CustomWorlds` (the owner's Torch install ships 18: Alien Planet, Alien System, Asteroid
Armory, Crashed Red Ship, Dead Drop Arena, Distant Moons, Earth Planet, Empty World, Green Station,
Home System, Lone Survivor, Mars Planet, Moon Base, Pertam Orbiter, Red Ship, Red Ship 2, Rival
Platforms, Star System).

- **`E2E_WORLD`** names the template, default **`Empty World`** (no planets, no voxels, no grids).
  Set it in the environment of the run script.
- After the Dedicated Server is installed, `e2e-prepare` checks that
  `<DS>/Content/CustomWorlds/$E2E_WORLD/Sandbox.sbc` exists. If it does not, it lists what the
  Dedicated Server ships and falls back, deterministically, to the first that exists of `Empty World`,
  `Lone Survivor`, `Red Ship`, `Green Station`, `Crashed Red Ship`, and then to the alphabetically
  first folder that holds a `Sandbox.sbc`. It logs which world it chose and why (look for `World:` in
  `prepare.log`). It stops only when the Dedicated Server ships no world at all. Worlds with planets
  or voxel maps (anything but `Empty World` here) can make tests that spawn grids in open space fail;
  the log says when the chosen world holds voxel maps.
- How the world reaches the server: Quasar's own world-template store is not needed. What Quasar's
  "Create From Template" does for a server is copy the template's world files, without the `Backup`
  folder, into a new folder of the server's saves path
  (`<data>/Magnetars/e2e/DedicatedServer/Saves/e2e`), which the server definition selects by name
  (`worldSaveName`). `e2e-prepare` does exactly that with the chosen world. A save needs a
  `Sandbox.sbc`, and Quasar rewrites its `Sandbox_config.sbc` on every start (skipping it with a
  warning when the file is missing; the log says if the chosen world has none).
- The helper's `!e2e clear` (and `!e2e reset`, which the tests run before every test) removes every
  grid and floating object of the world, whatever the template placed there, plus the identities,
  factions, bank accounts and safe zones that the helper created. Voxels, planets and what the
  template defines as factions or safe zones stay.

The config profile (`tests/docker/seed/profile.json.tmpl`) is offline, creative, with the economy on
and nothing that spawns by itself, and loads two plugins as Magnetar dev folders: Essentials with the
test identity (`tests/test-identity`, so ids, routes and data never collide with a production
install) and the helper. The helper is never listed in `Essentials.xml` and opens no socket.

Before every test the world is emptied (`!e2e reset`) and the default Essentials config is applied
again, so tests (the browser tests included) do not depend on each other. Essentials' own data files
(homes) are not reset.

## The compile check

Magnetar ignores `.csproj` files and compiles the `.cs` files of a dev folder itself when the server
starts, so a compile error in the helper or in the Essentials sources would only show up as a plugin
that silently does not load. After the Dedicated Server download and before Quasar starts,
`e2e-prepare` therefore builds, in a scratch copy:

- `tests/docker/helper/E2EHelper.csproj` (net10.0 only), and
- `ServerPlugin/ServerPlugin.csproj` with `-p:EssentialsTestIdentity=true`,

with `dotnet build`, against the Dedicated Server's assemblies (`-p:Dedicated64=/ds/DedicatedServer64`)
and Magnetar's PluginSdk (`-p:Magnetar=/opt/magnetar`, which holds `Libraries/MagnetarInterim`): the
property names of the repository's `Directory.Build.props`. A failure stops the run in `prepare.log`
with the compiler's message. `E2E_SKIP_PRECOMPILE=1` skips the step.

## Volumes and how to clean them

| Volume | Holds | Removed by the run script |
|---|---|---|
| `essentials-e2e-ds` | the Dedicated Server | never |
| `essentials-e2e-steamcmd` | SteamCMD and its home folder | never |
| `essentials-e2e-data` | Quasar's data: the world, profiles, plugins, logs | at the start of a run, unless `-KeepData` |

To start over completely:

```sh
docker compose -f tests/docker/compose.yaml down -v -t 180
```

removes all three (the next run downloads the Dedicated Server again). `docker image rm
essentials-e2e-quasar:local essentials-e2e-tests:local` removes the two built images.

## What is where

| Path | Purpose |
|---|---|
| `tests/docker/Dockerfile` | the Quasar image: the Quasar source clone, the Essentials Quasar plugin built against it with the test identity, Magnetar and SteamCMD from the Magnetar image, the sources and the seeds |
| `tests/docker/compose.yaml` | services `prepare` (one shot), `quasar`, `tests`; the three volumes |
| `tests/docker/scripts/e2e-prepare` | installs the Dedicated Server, chooses the world, compiles the helper and Essentials, seeds the data volume (POSIX sh) |
| `tests/docker/seed/` | templates of the server definition, the config profile, the dev-folder list, the access file and a homes backup |
| `tests/docker/helper/` | the E2E helper plugin (a Magnetar dev folder) and its blueprints |
| `tests/e2e/` | the Python tests, the Quasar client (`quasar.py`) and the world model (`harness.py`) |
| `tests/e2e/ui/` | the browser tests of the Essentials page (Playwright, axe) |
| `tests/e2e/Dockerfile` | the runner: the public Playwright Python image, `pytest`, `playwright`, axe-core's `axe.min.js` |

There is one runner container. It runs the operation tests (`@pytest.mark.e2e`) and the browser tests
(`@pytest.mark.e2e` and `@pytest.mark.ui`, in `tests/e2e/ui`) in the same pytest session. `-Filter` /
`--filter` is a pytest `-k` expression; `-NoUi` / `--no-ui` runs `-m "not ui"`. A plain `uv run
pytest` ignores `tests/e2e` (and so the browser tests).

## What is covered

| Test file | Covers |
|---|---|
| `test_01_boot.py` | boot smoke: status, `commands.list` count equals `Docs/Commands.md`, no `[ERROR]` lines in Magnetar's log, helper status |
| `test_02_quasar_ops.py` | Quasar operations round trip: `state.read`, `config.check`, `config.apply`, profiles save/load/delete |
| `test_03_cleanup.py` | `!ess admin cleanup scan/list/delete` on grids that differ in owner, NPC, block count and name |
| `test_04_blocks.py` | `!ess admin blocks count/on/off/remove` by general, type and subtype |
| `test_05_pcu_ownership.py` | PCU and ownership checks, admin transfer to an NPC identity |
| `test_06_fixship.py` | `!ess admin fixship <name>`, subgrids included |
| `test_07_conversion.py` | `!ess admin makeship` / `makestation` by grid name |
| `test_08_economy.py` | `!ess admin econ give/take/set/reset` on player accounts and the `eco` forms on faction accounts, `econ top`, `eco pay` (amount suffixes such as `5k` do not exist in the source; the test asserts the error) |
| `test_09_homes_persistence.py` | homes restore/list/delete/clear through the Essentials operations, a world save, a server restart through Quasar, and that the state persists |
| `test_10_permissions.py` | made-up callers at promote levels None, Moderator, Admin against a few commands; refusals reply `You do not have permission to use that command.` |

The module docstring of each file lists what it leaves out (`Not covered: ...`). The helper also has
a `!e2e safezone` creator and `!e2e dump safezones`; no voxel helper exists.

### The browser tests of the Essentials page (`tests/e2e/ui`)

They open the page of the **test identity** (`/essentials-test`, from `quasar-plugin.test.json`),
wait for the Blazor WebAssembly app to boot and the server state to arrive, and use it like an
administrator: every workflow is done through the page and then checked on the server through the
operations (`state.read`, `profiles.list`, `homes.list`, `automation.read`) and the console
(`!ess admin presets`, `!ess admin permissions`, `!e2e dump ...`). Each test starts from the same
baseline as the operation tests (the autouse reset: `!e2e reset` and the default config applied
through `config.apply`). The browser is Chromium with a new context per test; the clipboard is
allowed (the page's Copy buttons are read back) and the page's content security policy is bypassed
so axe can be injected. A failed test leaves `failed.png`.

| Test file | Covers |
|---|---|
| `test_ui_01_page.py` | boot with no console error and no failed request; the summary cards and the server menu; for every tab: a screenshot at 1920x1080, 1366x768 and 390x844, the axe report (tags `wcag2a`, `wcag2aa`, `wcag21a`, `wcag21aa`, `wcag22aa`, `best-practice`) and no horizontal scroll at 390 px |
| `test_ui_02_config.py` | the config editor: search, section links, unsaved state, Reset, Apply of a number, a switch and a choice, refusal of an invalid value, Validate, the discard dialog |
| `test_ui_03_profiles.py` | profiles: save, overwrite dialog, load (with the discard dialog), the assignment checkbox, delete and its dialog |
| `test_ui_04_automation.py` | the auto command editor (command and nested steps), the Automation tab's snapshot, filter and empty state, a text setting |
| `test_ui_05_presets.py` | block and cleanup presets, checked with `!ess admin presets` |
| `test_ui_06_permissions_discord.py` | the permission switch and the three rule editors (a rule is enforced for a made-up caller), the Discord relay settings and a channel entry |
| `test_ui_07_homes.py` | the Homes tab: load, delete (dialog), delete all, back up, restore (dialog), copy, the central sync card |
| `test_ui_08_other_tabs.py` | Logs (drain), Migration (find, check, import of a file that does not exist), Commands (list, filter, Use, Run, history, Enter), Status |
| `test_ui_09_keyboard.py` | Tab order, visible focus, Enter and Space on tabs, the server menu, the confirm dialog's focus handling |

Axe runs on every tab and on every dialog and state the tests open, scoped to the page's own root
element (`.ess-app`), not to Quasar's dashboard around it. A violation fails the test with the rule
id, impact, selector and help URL of each element; the full JSON of every run is kept in
`artifacts/e2e/ui`. The first run is likely to report real findings of the page.

## What stays manual

These need a caller's own character, which this suite does not create:

- commands that act on the grid a player is looking at or sitting in (`fixship` without a name,
  `claim`, `convert`, look-at forms of `cleanup` and `blocks`);
- `home add`, `home goto`, `tp` and every teleport;
- anything that depends on a player joining or leaving, MOTD on connect, and chat-mute behaviour;
- voxel and planet resets, GPS and safe-zone commands that need the player's position (the helper
  has no voxel support);
- the Quasar dashboard around the Essentials page (the page itself is tested);
- the Discord bot and the log relay to Discord.

## What rests on a guess

The browser tests were written from the razor sources of the page, not from a run. These are the
assumptions, so a first failure can be placed:

- **Sign-in.** A browser in the Quasar container's network namespace is "a browser on the Quasar
  machine": Quasar's trusted-network bypass (loopback, default role `admin`) signs it in with no
  login, because the destination (`127.0.0.1:8080`) is the public base URL. The page's own SDK
  session (`/_quasar/sdk/v1/session`) then works as in `quasar.py`. If Quasar shows its Steam
  sign-in instead, nothing in `tests/e2e/ui` will find the page.
- **Boot signal.** The app is booted when `.ess-app` and `nav.ess-tabs` are visible (the tabs only
  render after the server state arrived). One server means the page selects it by itself.
- **First-run dialogs of the dashboard** (setup guide, consent) are closed with a button named
  Close, Cancel, Dismiss, Skip, Not now, Later or Got it, if one is open when the page loads.
- **Selectors.** Tabs are `#ess-tab-<name>`, options are found by `#ess-opt-<OptionName>` (the
  property name of `PluginConfig`), list entries by `.ess-list-item` / `.ess-list-table-row` and
  their controls by their `aria-label`, which is assumed to be the member's name split into words
  (`ChannelId` is `Channel Id`). Enum captions are those of the `EnumCaption` attributes.
- **Values.** How `state.read` writes enums (the name or the number) is not known: the tests accept
  both. The `Presets: ...` and `Game role '...': deny '...' [Both]` console lines are those that the
  operations suite already asserts.
- **Browser console and requests.** "No problems" means no console error, no uncaught exception, no
  failed request and no HTTP status of 400 or more from Quasar, apart from `favicon.ico`. If
  Quasar's dashboard itself logs an error on load, the tests report it; tests that provoke a refusal
  on purpose (an invalid value, an unknown player, a missing file) allow refusal statuses.
- **The horizontal scroll check** reads the whole document, so a dashboard that scrolls sideways at
  390 px on its own would fail it.
- The Playwright image's system Python accepts `pip install --break-system-packages`; the image
  keeps its browsers where the package expects them; Chromium runs as the invoking user with
  `--no-sandbox` (Playwright's default) and 1 GB of shared memory.

## Checklist for the first run

The first run is the real test of the harness. In this order, look for:

1. `docker compose build --pull`: the versions line (`Quasar image version: ...; source version:
   ...`), the Quasar source commit, the Essentials Quasar plugin building against the cloned source
   (the clone must contain `Quasar.Plugin.Abstractions`), a Quasar image whose `Quasar.deps.json`
   has a `Quasar/<version>` entry (otherwise the version check prints a warning and is skipped),
   `/opt/magnetar` and `/opt/steamcmd` copied out of the Magnetar image (the paths are those of
   Magnetar's own Dockerfile), and the runner image (the Playwright image, then `pytest` and
   `playwright` from pip, `axe.min.js` from the npm stage).
2. `prepare.log`: the Quasar and Magnetar versions, SteamCMD running inside the Quasar image (it is
   32-bit; the image carries `lib32gcc-s1`), the Dedicated Server landing in `/ds/DedicatedServer64`,
   the `World:` line (which template, and why), then `Compiling the E2E helper`, `Compiling the
   Essentials server plugin` and `Both plugins compile`. A compile error shows here, with the
   compiler's message. Check that `/opt/magnetar/Libraries/MagnetarInterim/PluginSdk.dll` exists.
3. Quasar's log: the managed runtime reports SteamCMD and the `linux64` runtime ready from the
   copied folder, Magnetar from `/opt/magnetar` ("Failed checking latest Magnetar release.
   Continuing with installed runtime" is expected), the UI plugin `essentials.quasar.test` loads
   without a load error, and the server `e2e` starts.
4. Magnetar's `info_*.log`: both dev folders compile (the Essentials sources and the helper),
   Quasar.Agent attaches, and `linux-compat` and the other compatibility plugins load.
5. The Dedicated Server's log: the world loads, and a line `Game ready` appears (the runner waits
   for it through `logs.server.tail`; if the wording differs, that wait is the first thing to fix).
6. The runner: the SDK session (`GET /_quasar/sdk/v1/session`) is accepted without a login from
   loopback, `commands.run` returns the helper's JSON line, and `state.read` finds the companion.
7. The helper: its JSON replies match `tests/docker/helper` and the contract the Python tests parse
   (`tests/e2e/harness.py`), the blueprints load, and `!e2e clear` removes everything it should.
8. The browser tests (`tests/e2e/ui`): Chromium starts in the runner (shared memory, `HOME`), the
   page at `/essentials-test` opens without a Steam login, `.ess-app` appears, and the first
   test (`test_ui_01_page.py::test_the_page_boots_and_shows_the_server`) is the first thing to read:
   its failure message lists the console errors and failed requests. Then read the screenshots and
   `*.axe.json` of `artifacts/e2e/ui`: they are the first look at the page's accessibility.
9. Reply texts and syntaxes in the individual tests; a failure there is a test bug or a real
   regression, and the failure message shows the reply.
10. The restart in `test_09_homes_persistence.py` (the slowest test): the world saves, the server
    comes back and `Game ready` shows up again within the timeout.

Timeouts are variables of the runner container (`E2E_BOOT_TIMEOUT`, `E2E_RESTART_TIMEOUT`,
`E2E_HEALTH_TIMEOUT`, `E2E_UI_BOOT_TIMEOUT`, `E2E_UI_OPERATION_TIMEOUT`, in seconds); nothing in
this document is a measured duration.

## A hosted runner

`.github/workflows/e2e.yml` starts the suite by hand (`workflow_dispatch`) on a hosted runner. It
frees some disk space first, but a hosted runner may still not have room for the Dedicated Server
and the images (the Playwright image included); the workflow is a starting point, not a promise.
