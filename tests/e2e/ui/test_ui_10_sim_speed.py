# Copyright (c) 2021
# SPDX-License-Identifier: MIT
"""The Sim Speed tab: the auto commands whose trigger is Simulation speed.

Covered: the tab in the tab bar (before Automation) and its note about the
hysteresis, Add with the defaults, editing every field (name, compare,
threshold ratio, duration as HH:MM:SS, cooldown, the hysteresis checkbox that
enables the recovery ratio), steps (add, reorder with the move buttons, remove),
Apply and the config the server then holds (TriggerCount in seconds, Interval as
typed), ``!ess admin listauto`` and ``automation.read``, Clone (the copy keeps
the Sim Speed trigger, gets a unique name and its own steps), the dirty state,
Reset, that the tab and the Auto Commands list show the same entries (a changed
trigger moves an event in or out of the tab), the messages for refused values
(ratios, duration, cooldown, names) and that a refused text is not saved,
keyboard use, axe, and no sideways scroll at 390 px.

Not covered: that an event fires when sim speed drops (that is the server's
timer, covered by the unit tests of the scheduler and of the hysteresis).
"""

from __future__ import annotations

import re
from typing import TYPE_CHECKING

import pytest

from tests.e2e.harness import wait_for
from tests.e2e.quasar import as_bool, as_dict, as_float, as_list, as_str
from tests.expect import expect, expect_equal, expect_in

from .page import PHONE, ListEditor, button
from .support import config_list, member

if TYPE_CHECKING:
    from playwright.sync_api import Locator

    from tests.e2e.harness import World

    from .page import EssentialsUi

pytestmark = [pytest.mark.e2e, pytest.mark.ui]

TAB = "Sim Speed"
TAB_ID = "ess-tab-sim-speed"
AUTO = "AutoCommands"
EDITOR = ".ess-simspeed-editor"
NOTE = "#ess-sim-hysteresis-note"
SIM_SPEED = ("SimSpeed", 7)
LESS_THAN = ("LessThan", 0)
GREATER_THAN = ("GreaterThan", 1)
DEFAULT_NAME = "Sim speed event"
COPY = " copy"
STEP_COMMAND = '!notify "Warning Sim Speed Drop" 20000 Blue'
STEP_DELAY = "00:00:10"
DURATION_TEXT = "01:02:03"
DURATION_SECONDS = 3723.0
COOLDOWN_TEXT = "00:10:30"
RATIO_TEXT = "0.35"
RECOVERY_TEXT = "0.9"
DEFAULT_RATIO = 0.7
DEFAULT_SECONDS = 5.0
DEFAULT_COOLDOWN = "00:00:30"
DEFAULT_DURATION = "00:00:05"
WAIT_SECONDS = 10.0
POLL_SECONDS = 0.1

RATIO_MESSAGE = "Threshold Ratio must be a number from 0 to 1 (0.7 is 70%)."
RECOVERY_MESSAGE = "Recovery Ratio must be a number from 0 to 1 (0.7 is 70%)."
DURATION_MESSAGE = (
    "Duration must be HH:MM:SS, for example 00:00:05. 00:00:00 is allowed."
)
COOLDOWN_MESSAGE = (
    "Cooldown must be HH:MM:SS (hours 00 to 23) or D:HH:MM:SS, and at least 00:00:01."
)
NAME_REQUIRED = "Name is required."
NAME_TAKEN = "Another auto command already has this name."
NO_STEPS = "An event without steps does not run. Add a step."
NOTE_START = "Hysteresis prevents rapid re-triggering"

FOCUS_LABEL = """
() => {
    const element = document.activeElement;
    const labels = element.labels && element.labels.length
        ? element.labels[0].innerText : '';
    return (element.getAttribute('aria-label') || labels || element.innerText || '')
        .trim();
}
"""
WIDE_ELEMENTS = """
() => {
    const limit = window.innerWidth + 1;
    return [...document.querySelectorAll('.ess-simspeed-editor *')]
        .filter((element) => element.getBoundingClientRect().right > limit)
        .map((element) => element.tagName + '.' + element.className)
        .slice(0, 10);
}
"""


def open_tab(ui: EssentialsUi) -> ListEditor:
    """Open the Sim Speed tab and return its list of events."""
    ui.select_tab(TAB)
    ui.page.locator(EDITOR).wait_for()
    return ListEditor(ui.page.locator(EDITOR))


def control(row: Locator, label: str) -> Locator:
    """Return the control of an event whose label starts with ``label``."""
    return row.get_by_label(re.compile(rf"^\s*{re.escape(label)}", re.IGNORECASE))


def enter(box: Locator, text: str) -> None:
    """Type into a field and leave it, so the page reads the value."""
    box.fill(text)
    box.press("Tab")


def errors(row: Locator) -> list[str]:
    """Return the messages an event shows under its fields."""
    return [
        text.strip() for text in row.locator(".ess-list-field-error").all_inner_texts()
    ]


def wait_errors(row: Locator, expected: list[str]) -> None:
    """Wait until an event shows exactly these messages."""
    wait_for(
        lambda: errors(row) == expected,
        f"the messages {expected!r} (the page shows {errors(row)!r})",
        WAIT_SECONDS,
        POLL_SECONDS,
    )


def add_event(editor: ListEditor, name: str) -> Locator:
    """Add an event, name it and return its row."""
    index = editor.count()
    editor.add()
    editor.row(index).wait_for()
    row = editor.row(index)
    enter(control(row, "Name"), name)
    return row


def add_step(steps: ListEditor, command: str, delay: str = STEP_DELAY) -> None:
    """Add a step to an event and fill its command and delay."""
    index = steps.count()
    steps.add()
    steps.row(index).wait_for()
    steps.fill(index, "Command", command)
    steps.fill(index, "Delay", delay)


def commands(steps: ListEditor) -> list[str]:
    """Return the commands of the steps in the order the page shows them."""
    return [steps.value(index, "Command") for index in range(steps.count())]


def wait_commands(steps: ListEditor, expected: list[str]) -> None:
    """Wait until the steps show these commands in this order."""
    wait_for(
        lambda: commands(steps) == expected,
        f"the steps {expected!r} (the page shows {commands(steps)!r})",
        WAIT_SECONDS,
        POLL_SECONDS,
    )


def move_button(steps: ListEditor, index: int, *, down: bool) -> Locator:
    """Return the Move up or Move down button of one step."""
    kind = "down" if down else "up"
    return steps.row(index).locator(
        f":scope > .ess-list-item-head > .ess-list-row-actions > .ess-list-move-{kind}"
    )


def events_on_server(world: World) -> list[dict[str, object]]:
    """Return the auto commands of the live config."""
    return config_list(world, AUTO)


def snapshot_rows(world: World) -> list[dict[str, object]]:
    """Return the commands ``automation.read`` reports."""
    answer = world.client.essentials("automation.read", {"serverId": world.server_id})
    return [
        as_dict(row, "command") for row in as_list(answer.get("commands"), "commands")
    ]


def listed(world: World, name: str, trigger: str) -> list[str]:
    """Return the ``listauto`` lines of one command with this trigger."""
    prefix = f"- {name} [{trigger}]"
    lines = world.ess("!ess admin listauto")
    return [line for line in lines if line.startswith(prefix)]


def test_the_tab_sits_before_automation_and_opens_with_a_click(
    ui: EssentialsUi,
) -> None:
    """The tab is in the bar before Automation; it opens and explains the hysteresis."""
    ids = [
        as_str(tab, "tab id")
        for tab in as_list(
            ui.page.locator(".ess-tab").evaluate_all("tabs => tabs.map(t => t.id)"),
            "tab ids",
        )
    ]
    expect_equal(ids.index(TAB_ID), ids.index("ess-tab-config") + 1, "tab position")
    expect(ids.index(TAB_ID) < ids.index("ess-tab-automation"), "not before Automation")

    ui.select_tab(TAB)
    expect_equal(ui.panel.get_attribute("aria-label"), TAB, "label of the panel")
    ui.panel.get_by_role("heading", name=TAB).wait_for()
    empty = ui.page.locator(f"{EDITOR} .ess-list-empty", has_text="No sim speed")
    empty.wait_for()
    note = ui.page.locator(NOTE)
    expect_equal(note.get_attribute("role"), "note", "role of the note")
    expect_in(NOTE_START, note.inner_text(), "the hysteresis note")
    expect_equal(ui.config_state(), "In sync", "state of a fresh tab")
    expect(button(ui.page, "Reset").is_disabled(), "Reset is enabled without edits")


def test_add_creates_an_event_with_the_defaults(
    ui: EssentialsUi, world: World
) -> None:
    """Add makes a Less than 0.7 event for 5 seconds that the server then holds."""
    editor = open_tab(ui)
    editor.add()
    expect_equal(editor.count(), 1, "events after Add")
    editor.wait_focus(0)
    row = editor.row(0)
    expect_equal(control(row, "Name").input_value(), DEFAULT_NAME, "name")
    expect_equal(control(row, "Compare").input_value(), "LessThan", "compare")
    expect_equal(control(row, "Threshold Ratio").input_value(), "0.7", "threshold")
    expect_equal(control(row, "Duration").input_value(), DEFAULT_DURATION, "duration")
    expect_equal(control(row, "Cooldown").input_value(), DEFAULT_COOLDOWN, "cooldown")
    expect(not control(row, "Enable Hysteresis").is_checked(), "hysteresis is on")
    recovery = control(row, "Recovery Ratio")
    expect(recovery.is_disabled(), "the recovery ratio is enabled without hysteresis")
    expect_equal(recovery.input_value(), "0.7", "recovery ratio")
    expect_equal(editor.nested(0).count(), 0, "steps of a new event")
    expect_in(NO_STEPS, row.inner_text(), "the hint about the missing steps")
    expect_equal(errors(row), [], "messages of a new event")
    ui.wait_config_state("Unsaved changes")
    expect_in("!", ui.page.locator(f"#{TAB_ID}").inner_text(), "tab badge")
    ui.apply()

    saved = events_on_server(world)
    expect_equal(len(saved), 1, "auto commands on the server")
    entry = saved[0]
    expect_in(member(entry, "Trigger"), SIM_SPEED, "trigger")
    expect_in(member(entry, "Compare"), LESS_THAN, "compare")
    expect_equal(as_float(member(entry, "TriggerRatio")), DEFAULT_RATIO, "ratio")
    expect_equal(as_float(member(entry, "TriggerCount")), DEFAULT_SECONDS, "seconds")
    expect_equal(member(entry, "Interval"), DEFAULT_COOLDOWN, "cooldown")
    expect(not as_bool(member(entry, "HysteresisEnabled")), "hysteresis saved on")
    expect_equal(as_float(member(entry, "HysteresisRatio")), DEFAULT_RATIO, "recovery")


def test_the_hysteresis_checkbox_enables_the_recovery_ratio(
    ui: EssentialsUi,
) -> None:
    """The recovery ratio is disabled until Enable Hysteresis is ticked."""
    editor = open_tab(ui)
    editor.add()
    row = editor.row(0)
    checkbox = control(row, "Enable Hysteresis")
    recovery = control(row, "Recovery Ratio")
    expect_equal(checkbox.get_attribute("aria-describedby"), "ess-sim-hysteresis-note")
    expect(recovery.is_disabled(), "enabled before the checkbox is ticked")

    checkbox.set_checked(True)
    wait_for(recovery.is_enabled, "the recovery ratio to enable", WAIT_SECONDS)
    checkbox.set_checked(False)
    wait_for(recovery.is_disabled, "the recovery ratio to disable", WAIT_SECONDS)


def fill_every_field(editor: ListEditor, name: str) -> None:
    """Change every field of the first event."""
    row = editor.row(0)
    enter(control(row, "Name"), name)
    control(row, "Compare").select_option(label="Greater than")
    enter(control(row, "Threshold Ratio"), RATIO_TEXT)
    enter(control(row, "Duration"), DURATION_TEXT)
    enter(control(row, "Cooldown"), COOLDOWN_TEXT)
    control(row, "Enable Hysteresis").set_checked(True)
    enter(control(row, "Recovery Ratio"), RECOVERY_TEXT)
    add_step(editor.nested(0), STEP_COMMAND)


def check_every_field_on_server(world: World, name: str) -> None:
    """Check the event that ``fill_every_field`` made, as the server holds it."""
    saved = events_on_server(world)
    expect_equal(len(saved), 1, "auto commands on the server")
    entry = saved[0]
    expect_equal(member(entry, "Name"), name, "name")
    expect_in(member(entry, "Trigger"), SIM_SPEED, "trigger")
    expect_in(member(entry, "Compare"), GREATER_THAN, "compare")
    expect_equal(as_float(member(entry, "TriggerRatio")), float(RATIO_TEXT), "ratio")
    expect_equal(as_float(member(entry, "TriggerCount")), DURATION_SECONDS, "seconds")
    expect_equal(member(entry, "Interval"), COOLDOWN_TEXT, "cooldown")
    expect(as_bool(member(entry, "HysteresisEnabled")), "hysteresis was not saved")
    expect_equal(
        as_float(member(entry, "HysteresisRatio")), float(RECOVERY_TEXT), "recovery"
    )
    steps = [as_dict(step, "step") for step in as_list(member(entry, "Steps"))]
    expect_equal(len(steps), 1, "steps on the server")
    expect_equal(member(steps[0], "Command"), STEP_COMMAND, "step command")
    expect_equal(member(steps[0], "Delay"), STEP_DELAY, "step delay")


def test_every_field_is_edited_applied_and_read_back(
    ui: EssentialsUi, world: World
) -> None:
    """Each field reaches the server as the model says and shows again after Apply."""
    name = world.unique("uisim")
    editor = open_tab(ui)
    editor.add()
    fill_every_field(editor, name)
    ui.wait_config_state("Unsaved changes")
    ui.shot("sim-speed-edited")
    ui.apply()

    check_every_field_on_server(world, name)
    expect_equal(len(listed(world, name, "SimSpeed")), 1, "listauto lines")
    rows = [row for row in snapshot_rows(world) if row.get("name") == name]
    expect_equal(len(rows), 1, "automation.read rows")
    expect_in(rows[0].get("trigger"), SIM_SPEED, "trigger in automation.read")

    row = editor.row(0)
    expect_equal(control(row, "Duration").input_value(), DURATION_TEXT, "duration")
    expect_equal(control(row, "Cooldown").input_value(), COOLDOWN_TEXT, "cooldown")
    expect(control(row, "Enable Hysteresis").is_checked(), "hysteresis not shown")
    expect(control(row, "Recovery Ratio").is_enabled(), "recovery ratio is disabled")
    recovery = control(row, "Recovery Ratio")
    expect_equal(recovery.input_value(), RECOVERY_TEXT, "recovery")


def test_steps_are_added_reordered_and_removed(
    ui: EssentialsUi, world: World
) -> None:
    """The move buttons reorder the steps; the order is the one the server runs."""
    name = world.unique("uisteps")
    editor = open_tab(ui)
    add_event(editor, name)
    steps = editor.nested(0)
    for text in ("one", "two", "three"):
        add_step(steps, text)
    wait_commands(steps, ["one", "two", "three"])
    expect(move_button(steps, 0, down=False).is_disabled(), "first step moves up")
    expect(move_button(steps, 2, down=True).is_disabled(), "last step moves down")
    named = steps.row(1).get_by_role("button", name=re.compile(r"^Move two (up|down)$"))
    expect_equal(named.count(), 2, "move buttons named after the step")

    move_button(steps, 0, down=True).click()
    wait_commands(steps, ["two", "one", "three"])
    steps.wait_focus(1)
    move_button(steps, 2, down=False).click()
    wait_commands(steps, ["two", "three", "one"])
    steps.remove(1)
    wait_commands(steps, ["two", "one"])
    ui.apply()

    saved = events_on_server(world)
    stored = [as_dict(step, "step") for step in as_list(member(saved[0], "Steps"))]
    expect_equal([member(step, "Command") for step in stored], ["two", "one"], "order")
    expect_equal(len(listed(world, name, "SimSpeed")), 1, "listauto lines")
    expect_in("2 step(s)", listed(world, name, "SimSpeed")[0], "step count")


def test_clone_keeps_the_trigger_and_gives_a_unique_name(
    ui: EssentialsUi, world: World
) -> None:
    """A clone stays on the tab, copies the hysteresis settings and the steps."""
    name = world.unique("uiclone")
    editor = open_tab(ui)
    row = add_event(editor, name)
    control(row, "Enable Hysteresis").set_checked(True)
    enter(control(row, "Recovery Ratio"), RECOVERY_TEXT)
    add_step(editor.nested(0), STEP_COMMAND)

    editor.clone(0)
    expect_equal(editor.count(), 2, "events after Clone")
    editor.wait_focus(1)
    copy = editor.row(1)
    expect_equal(control(copy, "Name").input_value(), name + COPY, "name of the copy")
    expect(control(copy, "Enable Hysteresis").is_checked(), "hysteresis not copied")
    expect_equal(control(copy, "Recovery Ratio").input_value(), RECOVERY_TEXT)
    copied = editor.nested(1)
    expect_equal(commands(copied), [STEP_COMMAND], "steps of the copy")
    copied.fill(0, "Command", "changed in the copy")
    expect_equal(commands(editor.nested(0)), [STEP_COMMAND], "steps of the original")
    copied.fill(0, "Command", STEP_COMMAND)

    editor.clone(0)
    editor.row(2).wait_for()
    names = [control(editor.row(i), "Name").input_value() for i in range(3)]
    expect_equal(names, [name, f"{name} copy 2", name + COPY], "names after two Clones")
    ui.apply()

    saved = events_on_server(world)
    expect_equal([member(entry, "Name") for entry in saved], names, "names saved")
    for entry in saved:
        expect_in(member(entry, "Trigger"), SIM_SPEED, "trigger of an entry")
    for entry in saved[1:]:
        expect(as_bool(member(entry, "HysteresisEnabled")), "copy lost hysteresis")
        expect_equal(as_float(member(entry, "HysteresisRatio")), float(RECOVERY_TEXT))
    ids = [as_str(row.get("id"), "id") for row in snapshot_rows(world)]
    expect(all(ids), f"a command has no id: {ids}")
    expect_equal(len(set(ids)), len(saved), "the ids are not unique")
    for entry_name in names:
        expect_equal(len(listed(world, entry_name, "SimSpeed")), 1, "listauto lines")


def test_the_dirty_state_follows_edits_reset_and_apply(
    ui: EssentialsUi, world: World
) -> None:
    """Edits mark the page unsaved, Reset reverts them, Apply saves them."""
    editor = open_tab(ui)
    editor.add()
    ui.wait_config_state("Unsaved changes")
    expect(button(ui.page, "Reset").is_enabled(), "Reset is disabled with edits")
    button(ui.page, "Reset").click()
    ui.wait_config_state("In sync")
    ui.page.locator(f"{EDITOR} .ess-list-empty").wait_for()
    expect_equal(editor.count(), 0, "events after Reset")

    editor.add()
    ui.wait_config_state("Unsaved changes")
    ui.apply()
    ui.wait_config_state("In sync")
    ui.page.locator(f"#{TAB_ID} .ess-tab-badge").wait_for(state="detached")
    expect_equal(len(events_on_server(world)), 1, "auto commands on the server")


def test_the_tab_and_the_auto_commands_list_share_their_events(
    ui: EssentialsUi, world: World
) -> None:
    """A changed trigger moves an event between the two; nothing is saved twice."""
    name = world.unique("uishare")
    editor = open_tab(ui)
    add_event(editor, name)

    ui.select_tab("Config")
    ui.page.locator(f"#ess-opt-{AUTO}").wait_for()
    auto = ui.list_editor(AUTO)
    expect_equal(auto.count(), 1, "auto commands on the Config tab")
    expect_equal(auto.value(0, "Trigger"), "SimSpeed", "trigger on the Config tab")
    expect_equal(auto.value(0, "Name"), name, "name on the Config tab")
    expect_equal(auto.value(0, "TriggerCount"), "5", "seconds on the Config tab")
    expect_equal(auto.value(0, "Interval"), DEFAULT_COOLDOWN, "interval")
    auto.pick(0, "Trigger", "Timed (every interval)")

    editor = open_tab(ui)
    ui.page.locator(f"{EDITOR} .ess-list-empty").wait_for()
    expect_equal(editor.count(), 0, "events after the trigger changed")
    expect_in("1 other auto command", ui.page.locator(EDITOR).inner_text(), "count")
    expect_equal(ui.config_state(), "Unsaved changes", "state after a trigger change")

    ui.select_tab("Config")
    ui.page.locator(f"#ess-opt-{AUTO}").wait_for()
    auto.pick(0, "Trigger", "Simulation speed")
    editor = open_tab(ui)
    editor.row(0).wait_for()
    expect_equal(control(editor.row(0), "Name").input_value(), name, "name is back")
    ui.apply()
    expect_equal(len(listed(world, name, "SimSpeed")), 1, "listauto lines")


def test_refused_ratios_show_a_message_and_are_not_saved(
    ui: EssentialsUi, world: World
) -> None:
    """A ratio outside 0 to 1 is flagged, kept out of the model and not applied."""
    editor = open_tab(ui)
    editor.add()
    row = editor.row(0)
    control(row, "Enable Hysteresis").set_checked(True)
    threshold = control(row, "Threshold Ratio")
    for text in ("1.5", "-0.2", ""):
        enter(threshold, text)
        wait_errors(row, [RATIO_MESSAGE])
        expect_equal(threshold.get_attribute("aria-invalid"), "true", "aria-invalid")
        expect_in("-ratio-error", str(threshold.get_attribute("aria-describedby")))
    enter(control(row, "Recovery Ratio"), "2")
    wait_errors(row, [RATIO_MESSAGE, RECOVERY_MESSAGE])
    ui.apply()

    entry = events_on_server(world)[0]
    expect_equal(as_float(member(entry, "TriggerRatio")), DEFAULT_RATIO, "ratio saved")
    expect_equal(as_float(member(entry, "HysteresisRatio")), DEFAULT_RATIO, "recovery")

    enter(control(editor.row(0), "Threshold Ratio"), "1")
    wait_errors(editor.row(0), [])


def test_refused_times_show_a_message_and_are_not_saved(
    ui: EssentialsUi, world: World
) -> None:
    """A duration or cooldown that is not a time is flagged and not applied."""
    editor = open_tab(ui)
    editor.add()
    row = editor.row(0)
    duration = control(row, "Duration")
    for text in ("abc", "-00:00:05", "5", "00:00:61", ""):
        enter(duration, text)
        wait_errors(row, [DURATION_MESSAGE])
    expect_equal(duration.input_value(), "", "the refused text is kept in the field")
    cooldown = control(row, "Cooldown")
    for text in ("abc", "00:00:00", "25:00:00", "00:00:60", ""):
        enter(cooldown, text)
        wait_errors(row, [DURATION_MESSAGE, COOLDOWN_MESSAGE])
    ui.apply()

    entry = events_on_server(world)[0]
    expect_equal(as_float(member(entry, "TriggerCount")), DEFAULT_SECONDS, "seconds")
    expect_equal(member(entry, "Interval"), DEFAULT_COOLDOWN, "interval")


def test_a_duration_of_zero_and_a_day_cooldown_are_accepted(
    ui: EssentialsUi, world: World
) -> None:
    """00:00:00 is a valid duration; D:HH:MM:SS is stored as the server reads it."""
    editor = open_tab(ui)
    editor.add()
    row = editor.row(0)
    enter(control(row, "Duration"), "00:00:00")
    enter(control(row, "Cooldown"), "1:02:03:04")
    wait_errors(row, [])
    ui.apply()

    entry = events_on_server(world)[0]
    expect_equal(as_float(member(entry, "TriggerCount")), 0.0, "seconds")
    expect_equal(member(entry, "Interval"), "1.02:03:04", "interval")
    expect_equal(control(editor.row(0), "Duration").input_value(), "00:00:00")


def test_names_must_be_present_and_unique(ui: EssentialsUi) -> None:
    """An empty name and a name another auto command has are flagged."""
    editor = open_tab(ui)
    first = add_event(editor, "Lag one")
    second = add_event(editor, "Lag two")
    enter(control(second, "Name"), "LAG ONE")
    wait_errors(second, [NAME_TAKEN])
    wait_errors(first, [NAME_TAKEN])
    enter(control(second, "Name"), "")
    wait_errors(second, [NAME_REQUIRED])
    wait_errors(first, [])


def focus_label(ui: EssentialsUi) -> str:
    """Return the accessible name of the element that has the keyboard focus."""
    return str(ui.page.evaluate(FOCUS_LABEL))


def test_the_keyboard_reaches_every_control(ui: EssentialsUi) -> None:
    """Tab visits every control of an event in order; Space ticks the hysteresis."""
    ui.page.locator(f"#{TAB_ID}").focus()
    ui.page.keyboard.press("Enter")
    ui.page.locator(f"#{TAB_ID}[aria-current=page]").wait_for()
    editor = open_tab(ui)
    ui.page.get_by_role("button", name="Add sim speed event").focus()
    ui.page.keyboard.press("Enter")
    editor.wait_focus(0)

    expected = [
        f"Clone {DEFAULT_NAME}",
        "Remove entry",
        "Name",
        "Compare",
        "Threshold Ratio",
        "Duration (HH:MM:SS)",
        "Cooldown (HH:MM:SS)",
        "Enable Hysteresis",
        "Add step",
        "Add sim speed event",
    ]
    seen: list[str] = []
    for _ in expected:
        ui.page.keyboard.press("Tab")
        seen.append(focus_label(ui))
    expect_equal(seen, expected, "the focus order inside an event")

    control(editor.row(0), "Enable Hysteresis").focus()
    ui.page.keyboard.press("Space")
    wait_for(
        control(editor.row(0), "Recovery Ratio").is_enabled,
        "the recovery ratio to enable",
        WAIT_SECONDS,
        POLL_SECONDS,
    )
    ui.page.keyboard.press("Tab")
    wait_for(
        lambda: focus_label(ui) == "Recovery Ratio",
        "the keyboard focus on the recovery ratio",
        WAIT_SECONDS,
        POLL_SECONDS,
    )


def test_the_tab_passes_axe_and_does_not_scroll_sideways_on_a_phone(
    ui: EssentialsUi,
) -> None:
    """Axe finds nothing on a full event or on a message; 390 px shows no scroll."""
    editor = open_tab(ui)
    row = add_event(editor, "Lag warning")
    control(row, "Enable Hysteresis").set_checked(True)
    steps = editor.nested(0)
    add_step(steps, STEP_COMMAND)
    add_step(steps, "!ess admin listauto")
    ui.check_axe("sim-speed-event")

    enter(control(row, "Threshold Ratio"), "2")
    wait_errors(row, [RATIO_MESSAGE])
    ui.check_axe("sim-speed-message")

    ui.resize(PHONE[1], PHONE[2])
    ui.shot("sim-speed-event", PHONE[0])
    overflow = ui.horizontal_overflow()
    expect(overflow <= 0, f"the tab scrolls sideways by {overflow}px at {PHONE[0]}")
    wide = as_list(ui.page.evaluate(WIDE_ELEMENTS), "wide elements")
    expect_equal(wide, [], "elements wider than the phone window")
