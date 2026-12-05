#!/usr/bin/env python3
"""Inject Google Play release signing into the Godot export preset.

Godot never receives key material from this repository: the CI job (or a local
`./scripts/export.sh play`) supplies it through environment variables and this
script writes it only into files that are git-ignored:

  * game/.godot/export_credentials.cfg  — the encrypted-credential store Godot 4
    reads keystore passwords from (keyed by preset index *and* preset name, so
    either lookup style works across Godot 4.x point releases).
  * game/export_presets.cfg             — keystore *path* + alias, version code,
    version name (no secrets: passwords live in the credentials file only).

Environment:
  ANDROID_KEYSTORE_PATH        path to the release .keystore/.jks (required)
  ANDROID_KEY_ALIAS            key alias inside it (required)
  ANDROID_KEYSTORE_PASSWORD    store password (required)
  ANDROID_KEY_PASSWORD         key password (defaults to the store password)
  PLAY_VERSION_CODE            integer versionCode, must increase every upload
  PLAY_VERSION_NAME            human version, e.g. 1.0.0
  PLAY_PRESET                  preset name (default "Android (Play)")
"""
from __future__ import annotations

import os
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
PRESET_NAME = os.environ.get("PLAY_PRESET", "Android (Play)")


def fail(msg: str) -> None:
    print(f"prepare_preset: error: {msg}", file=sys.stderr)
    sys.exit(1)


def require(name: str) -> str:
    value = os.environ.get(name, "").strip()
    if not value:
        fail(f"{name} is not set (see docs/PLAY_STORE.md)")
    return value


def main() -> None:
    keystore = Path(require("ANDROID_KEYSTORE_PATH")).expanduser().resolve()
    if not keystore.is_file():
        fail(f"keystore not found at {keystore}")
    alias = require("ANDROID_KEY_ALIAS")
    store_pass = require("ANDROID_KEYSTORE_PASSWORD")
    key_pass = os.environ.get("ANDROID_KEY_PASSWORD", "").strip() or store_pass
    version_code = require("PLAY_VERSION_CODE")
    if not re.fullmatch(r"\d+", version_code):
        fail(f"PLAY_VERSION_CODE must be an integer, got {version_code!r}")
    version_name = os.environ.get("PLAY_VERSION_NAME", "1.0.0").strip()

    cfg_path = ROOT / "game" / "export_presets.cfg"
    text = cfg_path.read_text(encoding="utf-8")

    # Locate the preset block by its name= line, then its options section.
    match = re.search(
        r"^\[preset\.(\d+)\]\n(?:(?!\[).*\n)*?name=\"" + re.escape(PRESET_NAME) + r"\"",
        text,
        re.MULTILINE,
    )
    if not match:
        fail(f'preset "{PRESET_NAME}" not found in {cfg_path}')
    index = match.group(1)
    options_header = f"[preset.{index}.options]\n"
    if options_header not in text:
        fail(f"missing {options_header.strip()} in {cfg_path}")

    values = {
        "keystore/release": str(keystore),
        "keystore/release_user": alias,
        "version/code": version_code,
        "version/name": version_name,
    }
    head, _, tail = text.partition(options_header)
    for key, value in values.items():
        pattern = re.compile(rf"^{re.escape(key)}=.*$", re.MULTILINE)
        line = f'{key}="{value}"'
        if pattern.search(tail):
            tail = pattern.sub(lambda _m, line=line: line, tail, count=1)
        else:
            tail = line + "\n" + tail
    cfg_path.write_text(head + options_header + tail, encoding="utf-8")

    # Godot 4 reads keystore passwords from the credentials file, not the preset.
    cred_dir = ROOT / "game" / ".godot"
    cred_dir.mkdir(parents=True, exist_ok=True)
    cred_path = cred_dir / "export_credentials.cfg"
    existing = cred_path.read_text(encoding="utf-8") if cred_path.is_file() else ""
    if not existing.strip():
        existing = "; Godot export credentials — generated at build time, never committed.\n"
    for section in (f"preset.{index}", PRESET_NAME):
        block = (
            f"\n[{section}]\n\n"
            f'keystore/release_password="{store_pass}"\n'
            f'keystore/debug_password="{store_pass}"\n'
        )
        section_re = re.compile(rf"^\[{re.escape(section)}\]\n(?:(?!\[).*\n?)*", re.MULTILINE)
        if section_re.search(existing):
            existing = section_re.sub(block.lstrip("\n"), existing, count=1)
        else:
            existing += block
    cred_path.write_text(existing, encoding="utf-8")

    print(
        f"prepare_preset: preset {index} \"{PRESET_NAME}\" -> versionCode {version_code} "
        f"({version_name}), alias {alias}, keystore {keystore.name}"
    )
    print(f"prepare_preset: credentials written to {cred_path.relative_to(ROOT)}")


if __name__ == "__main__":
    main()
