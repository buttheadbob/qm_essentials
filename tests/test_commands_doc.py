"""The command reference is generated from the source; keep them in step."""

from __future__ import annotations

import commands
import generate_commands_doc


def test_doc_lists_every_command():
    doc = (generate_commands_doc.OUTPUT).read_text(encoding="utf-8")
    source = generate_commands_doc.commands()

    assert len(source) == len(commands.all_commands())
    for path, level, _ in source:
        assert f"`!ess {path}`" in doc, path
        assert level in commands.LEVELS


def test_doc_does_not_advertise_legacy_roots():
    doc = (generate_commands_doc.OUTPUT).read_text(encoding="utf-8")
    for legacy in ("!fixshipmod", "!fixshipmodid", "!reload ", "!stone ", "`!fixship`"):
        assert legacy not in doc, legacy
