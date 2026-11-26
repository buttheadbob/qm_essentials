"""Saved block and cleanup presets: listing, building and running them through
the same scheduler as auto commands."""

from __future__ import annotations

import prefabs
from conftest import wait_until

SITE = (0.0, 0.0, -2500.0)


def block_preset(name="Reactors", action="Off", selector="Type", value="Reactor"):
    return {
        "_tag": "BlockPreset",
        "Name": name,
        "Action": action,
        "Conditions": [],
        "Items": [
            {
                "_tag": "BlockPresetItem",
                "Selector": selector,
                "Value": value,
                "Delay": "",
            }
        ],
    }


def cleanup_preset(name="Loose objects", action="DeleteFloatingObjects"):
    return {
        "_tag": "CleanupPreset",
        "Name": name,
        "Action": action,
        "ApplyToAll": False,
        "Targets": [],
        "Conditions": [],
    }


def enabled(game, block_id: int) -> str:
    return game.block(block_id).get("enabled", "gone")


def test_a_block_preset_runs_through_the_scheduler(game):
    g = prefabs.Grid("Preset Plant", SITE, slab=(3, 1, 3))
    g.add("reactor", (0, 1, 0))
    g.add("battery", (2, 1, 0))
    game.spawn(g)
    game.configure(BlockPresets=[block_preset()])

    assert game.a.ess("admin runpreset Reactors") == (
        "Block preset 'Reactors' started with 1 step(s)."
    )
    wait_until(
        lambda: enabled(game, g.blocks["reactor"]) == "0",
        10,
        "the reactor to be switched off",
    )
    assert enabled(game, g.blocks["battery"]) == "1"


def test_presets_are_listed_and_unknown_names_are_reported(game):
    game.configure(
        BlockPresets=[block_preset()],
        CleanupPresets=[cleanup_preset()],
    )

    lines = game.a.ess("admin presets").splitlines()
    assert lines[0] == "Presets: 1 block, 1 cleanup"
    assert any(line.startswith("- Reactors [block, Off") for line in lines)
    assert any(line.startswith("- Loose objects [cleanup") for line in lines)

    assert game.a.ess("admin runpreset Missing") == "No block preset named 'Missing'."
    assert game.a.ess("admin runcleanup Missing") == "No cleanup preset named 'Missing'."


def test_a_cleanup_preset_can_be_started_and_cancelled(game):
    game.configure(CleanupPresets=[cleanup_preset()])

    assert game.a.ess('admin runcleanup "Loose objects"') == (
        "Cleanup preset 'Loose objects' started with 1 step(s)."
    )
    # The run may finish immediately; either way cancelling names what it can.
    reply = game.a.ess('admin cancelpreset "Loose objects"')
    assert reply == "No preset named 'Loose objects' is running." or reply.startswith(
        "Cancelled "
    )
