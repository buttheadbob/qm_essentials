"""New administration surfaces added by the merge: permission overview, config
validation and the Discord relay hooks."""

from __future__ import annotations


def test_permissions_overview_and_switch(game):
    assert game.a.ess("admin permissions").startswith("Command permissions are off.")
    assert game.a.ess("admin permissions on") == "Command permissions are now on."
    try:
        assert game.a.ess("admin permissions").startswith("Command permissions are on.")
    finally:
        assert game.a.ess("admin permissions off") == "Command permissions are now off."


def test_configcheck_reports_a_clean_config(game):
    lines = game.a.ess("admin configcheck").splitlines()
    assert lines == ["No configuration problems found."]


def test_discord_relay_commands(game):
    assert game.a.ess("admin discord").startswith("Discord logging is off;")
    assert game.a.ess("admin discord test").startswith("Test entry written.")
