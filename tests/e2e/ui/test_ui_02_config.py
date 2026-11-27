# Copyright (c) 2021
# SPDX-License-Identifier: MIT
"""The Config tab: search, sections, editing, Apply, Validate, Reset and Reload.

Covered: the settings search and the empty search result, the section links,
the unsaved-changes state (panel, summary card, tab badge), Reset, Apply of a
number, an on/off switch and a choice made with buttons, the server's refusal of
an invalid value shown as an error alert, Validate saved config, and the
dialog that asks before Reload discards edits (confirm, cancel, axe). Every
change is checked on the server through ``state.read``.

Not covered: the other list editors (test_ui_04 to test_ui_06) and profiles
(test_ui_03).
"""

from __future__ import annotations

from typing import TYPE_CHECKING

import pytest

from tests.expect import expect, expect_equal, expect_in

from .page import button
from .support import config_entry

if TYPE_CHECKING:
    from tests.e2e.harness import World

    from .page import EssentialsUi

pytestmark = [pytest.mark.e2e, pytest.mark.ui]

COOLDOWN = "HomeCooldownSeconds"
ENEMY_DISTANCE = "HomeEnemyDistance"
BALANCES = "PublicBalances"
IMPORT_MODE = "ImportMode"
UNSAVED = "Unsaved changes"
IN_SYNC = "In sync"
NEW_COOLDOWN = 77
NEW_DISTANCE = 321
DELETE_CAPTION = "Delete after verification"
DELETE_VALUES = ("Delete", 1)


def test_the_editor_shows_the_server_config(
    ui: EssentialsUi, default_config: dict[str, object]
) -> None:
    """The settings show what the server holds, and the state is in sync."""
    expect_equal(ui.config_state(), IN_SYNC, "state of the config panel")
    expect_equal(ui.number_of(COOLDOWN), str(default_config[COOLDOWN]), COOLDOWN)
    expect_equal(ui.switch_is_on(BALANCES), default_config[BALANCES], BALANCES)
    ui.check_axe("config-editor")


def test_search_narrows_the_settings_and_reports_no_match(ui: EssentialsUi) -> None:
    """The search field hides settings that do not match and says so when none does."""
    search = ui.page.get_by_label("Search settings")
    search.fill("cooldown")
    ui.page.locator(f"#ess-opt-{BALANCES}").wait_for(state="detached")
    expect(ui.page.locator(f"#ess-opt-{COOLDOWN}").is_visible(), "the match was hidden")
    search.fill("zzz-no-such-setting")
    ui.page.locator(".ess-empty", has_text="No settings match").wait_for()
    ui.check_axe("config-search-empty")
    search.fill("")
    ui.page.locator(f"#ess-opt-{BALANCES}").wait_for(state="attached")


def test_section_links_mark_the_section_they_jump_to(ui: EssentialsUi) -> None:
    """A click on a section link makes it the active one."""
    links = ui.page.locator(".ess-config-link")
    expect(links.count() > 1, "the section list has fewer than two links")
    links.nth(1).click()
    expect(
        "is-active" in (links.nth(1).get_attribute("class") or ""),
        "the clicked section link is not active",
    )


def test_editing_marks_the_config_unsaved_and_reset_reverts(
    ui: EssentialsUi, world: World, default_config: dict[str, object]
) -> None:
    """An edit shows as unsaved in three places; Reset brings the value back."""
    ui.set_number(COOLDOWN, NEW_COOLDOWN)
    ui.wait_config_state(UNSAVED)
    ui.page.locator(".ess-summary-card", has_text=UNSAVED).first.wait_for()
    expect_equal(
        ui.page.locator("#ess-tab-config .ess-tab-badge").inner_text(), "!", "tab badge"
    )
    button(ui.page, "Reset").click()
    ui.wait_config_state(IN_SYNC)
    expect_equal(ui.number_of(COOLDOWN), str(default_config[COOLDOWN]), COOLDOWN)
    expect_in("Reverted to the server configuration.", ui.notice_text(), "notice")
    expect_equal(
        config_entry(world, COOLDOWN), default_config[COOLDOWN], "server value"
    )


def test_apply_changes_a_number_a_switch_and_a_choice(
    ui: EssentialsUi, world: World, default_config: dict[str, object]
) -> None:
    """Apply sends the edits; the server holds them and a reload shows them."""
    expect(default_config[BALANCES] is True, "PublicBalances no longer defaults to on")
    ui.set_number(COOLDOWN, NEW_COOLDOWN)
    ui.set_number(ENEMY_DISTANCE, NEW_DISTANCE)
    ui.set_switch(BALANCES, on=False)
    ui.choose_segment(IMPORT_MODE, DELETE_CAPTION)
    ui.wait_config_state(UNSAVED)
    ui.shot("config-edited")
    ui.apply()
    ui.wait_config_state(IN_SYNC)
    expect_equal(config_entry(world, COOLDOWN), NEW_COOLDOWN, COOLDOWN)
    expect_equal(config_entry(world, ENEMY_DISTANCE), NEW_DISTANCE, ENEMY_DISTANCE)
    expect(config_entry(world, BALANCES) is False, f"{BALANCES} was not turned off")
    expect_in(config_entry(world, IMPORT_MODE), DELETE_VALUES, IMPORT_MODE)
    check = world.client.essentials("config.check", {"serverId": world.server_id})
    expect_equal(check.get("problems"), [], "config.check after apply")
    ui.open()
    expect_equal(
        ui.number_of(COOLDOWN), str(NEW_COOLDOWN), "value after a reload of the page"
    )
    expect(not ui.switch_is_on(BALANCES), f"{BALANCES} shows on after a reload")


def test_the_server_refuses_an_invalid_value(
    ui: EssentialsUi, world: World, default_config: dict[str, object]
) -> None:
    """A negative cooldown is refused: the alert says why, the server keeps it."""
    ui.set_number(COOLDOWN, -5)
    ui.allow_refusals()
    ui.wait_config_state(UNSAVED)
    ui.dismiss_alerts()
    button(ui.page, "Apply changes").click()
    error = ui.wait_error("cooldown cannot be negative")
    expect_in("cooldown cannot be negative", error, "error alert")
    ui.check_axe("config-error-alert")
    expect_equal(
        config_entry(world, COOLDOWN), default_config[COOLDOWN], "server value"
    )
    expect_equal(ui.config_state(), UNSAVED, "the edit stays in the editor")
    ui.page.get_by_role("button", name="Dismiss error").click()
    ui.page.locator(".ess-alert-error").wait_for(state="detached")


def test_validate_saved_config_reports_no_problem(ui: EssentialsUi) -> None:
    """Validate saved config, on two tabs, reports a clean config."""
    ui.dismiss_alerts()
    button(ui.page, "Validate saved config").click()
    ui.wait_notice("No configuration problems found.")
    ui.select_tab("Status")
    ui.dismiss_alerts()
    button(ui.page, "Validate saved config").click()
    ui.wait_notice("No configuration problems found.")


def test_reload_asks_before_it_discards_edits(ui: EssentialsUi) -> None:
    """Reload with edits opens a dialog: Cancel keeps them, confirming drops them."""
    ui.set_number(COOLDOWN, NEW_COOLDOWN)
    ui.wait_config_state(UNSAVED)
    reload_button = button(ui.page.locator(".ess-config-toolbar"), "Reload")
    reload_button.click()
    ui.wait_dialog("Discard unsaved changes?")
    ui.check_axe("discard-dialog")
    ui.shot("discard-dialog")
    ui.cancel_dialog()
    expect_equal(ui.number_of(COOLDOWN), str(NEW_COOLDOWN), "the edit after Cancel")
    reload_button.click()
    ui.wait_dialog("Discard unsaved changes?")
    ui.confirm_dialog("Discard and reload")
    ui.wait_config_state(IN_SYNC)
    expect(ui.number_of(COOLDOWN) != str(NEW_COOLDOWN), "the edit survived the reload")
