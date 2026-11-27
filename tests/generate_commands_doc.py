# Copyright (c) 2021
# SPDX-License-Identifier: MIT
"""Generate Docs/Commands.md from the server plugin's command attributes.

Run from the repository root:

    python -m tests.generate_commands_doc

The output is the authoritative command reference: every [Command] in
ServerPlugin is listed with its permission level. The test suite also checks the
admin-path rule, so this file and the tests agree with the source.
"""

from __future__ import annotations

import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SOURCE = ROOT / "ServerPlugin"
OUTPUT = ROOT / "Docs" / "Commands.md"
LEVELS = ["None", "Scripter", "Moderator", "SpaceMaster", "Admin", "Owner"]

_COMMAND = re.compile(
    r'\[Command\(\s*"((?:[^"\\]|\\.)*)"\s*,\s*"((?:[^"\\]|\\.)*)"\s*\)\]',
    re.DOTALL,
)
_PERMISSION = re.compile(r"\[Permission\(MyPromoteLevel\.(\w+)\)\]")


def unescape(text: str) -> str:
    """Return the text of a C# string literal with its escapes resolved."""
    return text.replace(r"\"", '"').replace(r"\\", "\\")


def commands() -> list[tuple[str, str, str]]:
    """Return every command as (command, permission level, description)."""
    found: list[tuple[str, str, str]] = []
    for path in sorted(SOURCE.rglob("*.cs")):
        text = path.read_text(encoding="utf-8-sig")
        for match in _COMMAND.finditer(text):
            command = unescape(match.group(1))
            description = unescape(match.group(2)).replace("|", r"\|")
            tail = text[match.end() : match.end() + 400]
            permission = _PERMISSION.search(tail)
            level = permission.group(1) if permission else "Admin"
            found.append((command, level, description))
    return sorted(set(found))


def table(rows: list[tuple[str, str, str]]) -> list[str]:
    """Return the lines of a Markdown table of the commands."""
    lines = ["| Command | Permission | Description |", "|---|---|---|"]
    for command, level, description in rows:
        path = f"!ess {command}".strip()
        lines.append(f"| `{path}` | {level} | {description} |")
    return lines


def main() -> None:
    """Write Docs/Commands.md."""
    all_commands = commands()
    player = [row for row in all_commands if not row[0].startswith("admin")]
    admin = [row for row in all_commands if row[0].startswith("admin")]

    lines = [
        "# Chat Commands",
        "",
        "Essentials has exactly two command forms: `!ess <command>` for players and",
        "`!ess admin <command>` for Moderator, SpaceMaster, Admin and Owner. There are",
        "no aliases, legacy roots or short forms.",
        "",
        "This file is generated from the `[Command]` attributes by",
        "`python -m tests.generate_commands_doc`. Do not edit it by hand.",
        "",
        '**Arguments:** `<required>`, `[optional]`. Quote `"multi word"` values.',
        "Booleans accept `true/false`, `yes/no`, `on/off`, `1/0`.",
        "",
        "**Permissions** use Space Engineers promote levels, lowest to highest:",
        "`None` < `Scripter` < `Moderator` < `SpaceMaster` < `Admin` < `Owner`.",
        "Commands without an explicit level require **Admin**.",
        "",
        f"**{len(all_commands)} commands**: {len(player)} player, {len(admin)} admin.",
        "",
        "## Player commands",
        "",
        *table(player),
        "",
        "## Admin commands",
        "",
        *table(admin),
        "",
        "## Notes",
        "",
        (
            "- `!ess admin` and `!ess admin help` list the admin commands available "
            "to the caller."
        ),
        "- `!ess help` lists every command available to the caller.",
        "- `!help` is the host's cross-plugin command list.",
        (
            "- Command permission rules can further restrict any path; see the "
            "Permissions tab."
        ),
        "- The server console may run every command.",
        "",
    ]

    OUTPUT.write_text("\n".join(lines), encoding="utf-8")
    sys.stdout.write(f"Wrote {OUTPUT} with {len(all_commands)} commands\n")


if __name__ == "__main__":
    main()
