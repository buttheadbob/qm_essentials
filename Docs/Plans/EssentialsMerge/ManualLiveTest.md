# Essentials Test on Quasar 1.7 - manual live test

## Instance

| Item | Value |
|---|---|
| URL | `http://127.0.0.1:8091/essentials-test` |
| Quasar | 1.7.0.4 |
| Essentials test plugin | `essentials.quasar.test`, `Essentials Test`, `1.2.0-test` |
| Route | `/essentials-test` (the production `/essentials` route returns 404 here) |
| Data | `E:\QuasarTest\Data-Essentials` |
| Plugin package | `E:\QuasarTest\essentials-plugin` |
| Log | `E:\QuasarTest\Data-Essentials\Logs\quasar.log` |
| Process | PID in `E:\QuasarTest\essentials-test.pid` |

This is a separate instance from the 8090 fixture and 8080 production. Do not touch those.

The test package uses different plugin, companion, assembly and data ids so it cannot collide with a hub-installed Essentials:

| Item | Production | Test |
|---|---|---|
| Quasar id | `essentials.quasar` | `essentials.quasar.test` |
| Quasar name | `Essentials` | `Essentials Test` |
| Route | `/essentials` | `/essentials-test` |
| Worker assembly | `EssentialsQuasar.dll` | `EssentialsQuasarTest.dll` |
| Browser assembly | `Essentials.Quasar.Browser.dll` | `Essentials.Quasar.Browser.Test.dll` |
| Companion id | `Essentials` | `EssentialsTest` |
| Magnetar assembly | `Essentials.dll` | `EssentialsTest.dll` |
| Server data | `UserData/Essentials` | `UserData/EssentialsTest` |
| Discord command | `/essentials` | `/essentials-test` |

The page shows a **Test build** badge next to the Quasar plugin eyebrow.

## Sign-in

The instance copied `rbac.json`, the completed `HostedPanel` state and the data-protection key from the 8090 test instance. The existing 8090 test-administrator session may carry over.

If asked, sign in as the same test administrator as 8090 (Steam ID `76561198000000000`, role `admin`). Do not change RBAC.

## Scope

**Phase A - current instance.** Check navigation, authorization, layout, empty/loading/error states and the new visual shell. The prepared test server is running, so the page should show it rather than the empty state.

**Phase B - the prepared test server.** A server running the production Essentials companion does not count for the test UI.

A test server definition named `server-e8899c42d7dc` exists in this Quasar instance and is currently running. Its Quasar profile is `essentials test`; the profile selects the **Essentials Test** dev folder (manifest id `9C4E7A21-6B3D-4F8A-9E2C-5A1D7B0F3C64`). The dev folder is registered in `E:\QuasarTest\Data-Essentials\dev-folders.json` and points at `E:\QuasarTest\essentials-test-dev`, a source snapshot with `EssentialsTest.xml`. Magnetar compiled it and loaded `EssentialsTest` at 10:00; the API check returned `"plugin":"EssentialsTest"`, `"enabled":true`, `"worldLoaded":true`. Select `server-e8899c42d7dc` on the Essentials page.

The test plugin appears in the Quasar plugin catalog as **Essentials Test** with a **Local dev folder** label, next to the production **Essentials** dev folder. It will not appear as a MagnetarHub entry. If the source changed, refresh the fixture from the repository before starting the server; the dev folder builds the copied source.

## Phase A - startup and navigation

- [ ] `http://127.0.0.1:8091/api/health` returns `{"status":"ok"}`.
- [ ] `http://127.0.0.1:8091/essentials-test` returns the dashboard; `/essentials` returns 404.
- [ ] The sidebar shows **Essentials Test**, not **Essentials**.
- [ ] The **Essentials Test** link is in the top **Control plane** nav group, next to Dashboard/Configs/Worlds/Plugins, not under **Infrastructure & tools**.
- [ ] No first-time setup dialog appears. If it does, stop and report it.
- [ ] The page header shows **Essentials Test** and the **Test build** badge.
- [ ] No red DevTools console errors.
- [ ] Network requests for `Essentials.Quasar.Browser.Test.dll` and the plugin stylesheet return 200.
- [ ] The page uses the new design: rounded hero, brand mark, summary cards, icon tabs, cards and switches.
- [ ] The hero has both rounded corners in the Config tab as well as every other tab; there is no dark strip at the right edge.
- [ ] The footer says `Essentials Test 1.2.0` and names the selected server.

## Phase A - authorization

- [ ] As the test administrator the page is fully visible.
- [ ] In a private window without a session, or as a non-admin user, `/essentials-test` does not show admin data. It redirects or reports denied access.
- [ ] Directly entering `/essentials-test` without a session does not leak data.

## Phase A - server picker, toolbar and states

- [ ] The header has **Refresh server** (primary) and **Find servers** (secondary).
- [ ] **Refresh server** is disabled while no server is selected.
- [ ] **Find servers** is enabled and does not throw.
- [ ] The server picker is a card-like button, not a raw `<select>`; clicking it opens a menu.
- [ ] The menu shows `No connected servers found yet` when empty, with a **Find servers** action.
- [ ] The page shows the empty state **No servers found** or **Choose a server**, not a raw error.
- [ ] The **Last updated** text says `Not loaded yet` before a state load.
- [ ] No summary cards or tabs are shown while no server is selected; the page does not show stale data.
- [ ] The **Find servers** and **Refresh server** labels and tooltips make the difference clear: Refresh reloads the selected server; Find servers re-queries the server list.
- [ ] If a server appears, selecting it shows either the summary cards or a readable companion error. Record the exact text.
- [ ] A server without the EssentialsTest companion shows the companion message inline, not the Quasar SDK's red "Something went wrong" toast.
- [ ] Selecting a server no longer clears the page silently while another action is busy; the server options are disabled during a request.

## Phase A - layout, theme and accessibility

- [ ] Light theme: text, cards, inputs and buttons are readable.
- [ ] Dark theme: text, cards, inputs and buttons are readable; no white-on-white or black-on-black.
- [ ] Window at about 800 px: hero actions and summary cards reflow; tabs scroll horizontally instead of stacking into a wall.
- [ ] Window at about 500 px: server picker, actions and cards stay usable; tables scroll inside their cards; no horizontal page overflow.
- [ ] Tab through the page: focus rings are visible; tab buttons are reachable; inputs have labels.
- [ ] A focused boolean switch shows a focus ring on the switch track, not on an invisible input.
- [ ] In a confirmation modal, Tab and Shift+Tab stay inside the dialog; closing it returns focus to the button that opened it.
- [ ] Closing or reloading the tab with unsaved edits shows the browser's leave-page warning.
- [ ] Open and close the server menu with Escape or a click outside; it does not leave a backdrop blocking the page.
- [ ] The page respects `prefers-reduced-motion` (no essential information depends on animation).
- [ ] No unhandled exception toast/dialog; alerts are dismissible with the X button.

## Phase B - with an EssentialsTest server

Select the server first. Record its display name and id.

### Summary and tabs

- [ ] Summary cards show Plugin (Enabled/Disabled), World, Pending logs, Central homes and Config status.
- [ ] Clicking a summary card switches to the relevant tab.
- [ ] Tabs are Config, Automation, Homes, Logs, Migration, Commands and Status, with icons.
- [ ] Config shows a dot/badge when dirty; Logs shows a pending count; Homes shows a central count.
- [ ] The active tab has a clear underline/pill and the tab panel updates without a full page reload.

### Config

- [ ] The config toolbar has search, **Apply changes**, **Validate saved config**, **Reset** and **Reload**.
- [ ] The saved-config label is explicit: unsaved editor values are not validated.
- [ ] Search filters settings across tabs; clearing it restores every section.
- [ ] The section navigation jumps to the matching section card and keeps `/essentials-test` in the address bar; it never opens the Quasar dashboard.
- [ ] Section items are left-aligned, group headings are separated, the clicked section is highlighted, and the panel scrolls internally on a short window instead of stretching the page.
- [ ] Booleans are switches, not raw checkboxes. A currently-true setting shows **On**; toggle, apply, reload, and confirm it persisted.
- [ ] Enums with four or fewer values are segmented buttons; larger enums are selects. A non-default enum shows the correct name after reload.
- [ ] Numeric inputs respect min/max and reject invalid text with a readable message.
- [ ] The Config tab starts with a short hint banner explaining the section list, Add buttons, dropdowns and Apply.
- [ ] List settings are tables or row editors, not raw JSON. Player/Game Role/Discord Role rules show Subject, Command, Allowed and Scope; the Command field offers the 196 server command paths as datalist suggestions and still accepts custom paths.
- [ ] Home Rank Limits, Info Commands, Cleanup Look Notices and Discord Log Handlers use structured editors. Cleanup/Block Presets show Targets, Conditions and Items as nested tables with Condition/Selector dropdowns and an `HH:MM:SS` delay default; no JSON textarea remains.
- [ ] Adding a row, applying, reloading and removing it leaves exactly the expected number of rows; removing every row and applying clears the list (no duplicates or hidden empty entries).
- [ ] Auto Commands → Day Of Week shows seven day checkboxes, starts on **Every day**, allows Tuesday + Wednesday together, and applies as `"Tuesday, Wednesday"`.
- [ ] `Apply changes` shows a success notice and reloads the state; failure keeps the edits and shows the error.
- [ ] `Validate saved config` reports a clean config or readable problems above the content.
- [ ] `Reset` restores the last server-loaded config and clears the dirty state.
- [ ] `Reload` or **Refresh server** with unsaved edits opens a modal; Cancel keeps the edits, the confirm action discards them.
- [ ] Profile controls: choose, save as, load, delete. Delete opens a confirmation modal.
- [ ] Saving a profile saves the edits currently on screen, not the previously loaded profile.
- [ ] Saving over an existing profile asks for confirmation before overwriting.
- [ ] Loading a profile with unsaved edits opens a discard-and-load modal; Cancel keeps the edits.
- [ ] Loading a profile marks the form dirty and says Apply is needed.

### Automation

- [ ] Opening Automation loads the snapshot without an extra Refresh click; the empty/loading state resolves.
- [ ] **Refresh snapshot** loads the state; while loading, the page shows an empty/loading card rather than stale data.
- [ ] The filter search narrows commands by name/trigger/problem.
- [ ] The table shows Name, Trigger, Steps, Running, Next, Last and Problem.
- [ ] Running counts and problem values use readable badges/colours.
- [ ] Running runs show a progress bar and `Step N of M`.
- [ ] Empty commands/runs show clear empty states.

### Homes

- [ ] The player field suggests previously loaded players (datalist), while still accepting a name or Steam ID.
- [ ] `Load homes` shows homes or `No homes for <player>`.
- [ ] Each row has **Copy** for the position and **Delete**.
- [ ] Delete opens a modal naming the home, player and server; Cancel does nothing.
- [ ] `Delete all` opens a modal; it is not a two-click inline button.
- [ ] `Back up` writes a per-server backup and shows the path; the path has a copy button.
- [ ] `Restore` opens a modal explaining that it adds homes and does not remove existing ones.
- [ ] The central sync card shows home and delete-marker counts.
- [ ] A player mismatch shows the "list belongs to..." warning and disables deletion.

### Logs

- [ ] `Drain 50 entries` reports the count or `No log entries were pending.`
- [ ] Draining twice keeps the earlier unposted entries; the notice reports how many are waiting.
- [ ] The filter searches drained entries; clearing it restores them.
- [ ] Each entry has a copy button; **Copy** copies all drained entries.
- [ ] `Post to Discord` is disabled when nothing is drained.
- [ ] Posting reports the result; a refusal is shown as an error, not as "no entries".
- [ ] Draining removes entries from the server buffer.

### Migration

- [ ] `Find legacy configs` shows source cards or a clear empty state.
- [ ] `Use` fills the path; the path has a copy button.
- [ ] `Check` returns a result card/pre with imported/skipped/errors.
- [ ] `Import` opens a modal naming the path, server and archive behaviour; Cancel does nothing.
- [ ] A successful import says the values are live; a failed import keeps the legacy file.

### Commands

- [ ] The command field offers the loaded command list as suggestions. Opening Commands loads the list without a separate click.
- [ ] Enter in the command field runs a complete command; the terminal shows the output.
- [ ] Typing a prefix and pressing Enter first accepts the datalist suggestion; the next Enter (or **Run**) runs it.
- [ ] Recent commands appear as clickable chips.
- [ ] Copy copies the terminal output.
- [ ] `Load command list` fills the searchable command cards with path, permission and description.
- [ ] An invalid command shows a readable error.

### Status

- [ ] Status cards show Session, Plugin, Enabled, World, Config file, Pending logs and Last refresh.
- [ ] Copy copies the config path.
- [ ] Validate saved config shows problems or the clean empty state.
- [ ] The header's last-updated timestamp matches the state refresh.

### Permissions

- [ ] The permission rule sections show a list editor with **Add entry**, not a JSON textarea.
- [ ] Adding a rule, filling Subject/Command/Allowed/Scope and applying writes it to the server; removing it and applying clears it.
- [ ] The page requires `CanEditConfigs`.
- [ ] Home delete/clear, log drain/post, commands and imports require `CanControlServers`.
- [ ] Backups and restore remain available to `CanEditConfigs`.
- [ ] If a lower role is available, verify denied actions are refused, not just hidden.

## If something fails

Record:

1. The URL and tab.
2. The exact control and expected versus actual result.
3. A screenshot.
4. Browser Console and Network errors.
5. The last 100 lines of `E:\QuasarTest\Data-Essentials\Logs\quasar.log`.
6. Whether a server was selected, its display name/id, and whether its companion id was `EssentialsTest`.
7. Whether the page showed the **Test build** badge and the sidebar said **Essentials Test**.

Do not modify the 8090 fixture or the 8080 production service.

## Stop and restart

Stop only this instance:

```powershell
powershell -ExecutionPolicy Bypass -File E:\QuasarTest\run-essentials-test.ps1 -Stop
```

Restart it:

```powershell
powershell -ExecutionPolicy Bypass -File E:\QuasarTest\run-essentials-test.ps1
```

The script uses the PID file and never stops 8090 or 8080.
