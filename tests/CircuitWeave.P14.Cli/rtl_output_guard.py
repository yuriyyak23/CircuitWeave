#!/usr/bin/env python3
"""Check that a P14 smoke run does not add, remove, or change RTL fixtures."""

from __future__ import annotations

import argparse
import hashlib
import json
import sys
import tempfile
from pathlib import Path
from typing import Any


SCHEMA = "circuitweave.p14-rtl-output-baseline/v1"
RTL_SUFFIXES = {".sv", ".v"}


def inventory(root: Path) -> dict[str, str]:
    root = root.resolve(strict=True)
    files: dict[str, str] = {}
    for path in root.rglob("*"):
        if path.suffix.lower() not in RTL_SUFFIXES:
            continue
        if path.is_symlink():
            raise ValueError(f"RTL inventory contains a symlink: {path.relative_to(root)}")
        if not path.is_file():
            continue
        digest = hashlib.sha256(path.read_bytes()).hexdigest()
        files[path.relative_to(root).as_posix()] = digest
    return dict(sorted(files.items()))


def snapshot(root: Path, manifest_path: Path) -> None:
    value = {"schema": SCHEMA, "files": inventory(root)}
    manifest_path.parent.mkdir(parents=True, exist_ok=True)
    manifest_path.write_text(json.dumps(value, sort_keys=True, separators=(",", ":")) + "\n",
                             encoding="utf-8")
    print(f"P14 RTL baseline recorded: {len(value['files'])} files")


def verify(root: Path, manifest_path: Path) -> bool:
    value: Any = json.loads(manifest_path.read_text(encoding="utf-8"))
    if not isinstance(value, dict) or set(value) != {"schema", "files"} or value["schema"] != SCHEMA:
        raise ValueError("Invalid P14 RTL baseline manifest")
    expected = value["files"]
    if not isinstance(expected, dict) or any(not isinstance(k, str) or not isinstance(v, str) for k, v in expected.items()):
        raise ValueError("Invalid P14 RTL baseline inventory")
    actual = inventory(root)
    if actual == expected:
        print(f"P14 RTL output guard passed: {len(actual)} existing files unchanged")
        return True
    for name in sorted(set(expected) | set(actual)):
        if name not in actual:
            print(f"P14 RTL output guard failed: removed {name}", file=sys.stderr)
        elif name not in expected:
            print(f"P14 RTL output guard failed: unexpected RTL {name}", file=sys.stderr)
        elif actual[name] != expected[name]:
            print(f"P14 RTL output guard failed: changed {name}", file=sys.stderr)
    return False


def self_test() -> None:
    with tempfile.TemporaryDirectory(prefix="cw-p14-rtl-guard-") as temporary:
        base = Path(temporary)
        root = base / "workspace"
        root.mkdir()
        fixture = root / "TrackedGolden.sv"
        fixture.write_text("module tracked_golden; endmodule\n", encoding="utf-8")
        manifest = base / "baseline.json"
        snapshot(root, manifest)
        if not verify(root, manifest):
            raise AssertionError("unchanged existing RTL must pass")

        fixture.unlink()
        if verify(root, manifest):
            raise AssertionError("removed existing RTL must fail")
        fixture.write_text("module tracked_golden; endmodule\n", encoding="utf-8")

        generated = root / "unexpected.v"
        generated.write_text("module unexpected; endmodule\n", encoding="utf-8")
        if verify(root, manifest):
            raise AssertionError("new RTL must fail")
        generated.unlink()

        fixture.write_text("module tracked_golden; wire changed; endmodule\n", encoding="utf-8")
        if verify(root, manifest):
            raise AssertionError("changed existing RTL must fail")

        fixture.write_text("module tracked_golden; endmodule\n", encoding="utf-8")
        linked = root / "Linked.sv"
        try:
            linked.symlink_to(fixture)
        except (NotImplementedError, OSError) as error:
            print(f"SKIP P14 RTL symlink negative (host cannot create symlinks: {error})")
        else:
            try:
                verify(root, manifest)
            except ValueError as error:
                if "symlink" not in str(error).lower():
                    raise
            else:
                raise AssertionError("symlink RTL must fail closed")
            finally:
                linked.unlink(missing_ok=True)
            print("P14 RTL symlink negative passed (symlink refused).")
    print("P14 RTL output guard self-test passed (unchanged baseline accepted; removed/new/changed RTL refused; symlink refused or host-skip recorded).")


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    subparsers = parser.add_subparsers(dest="command", required=True)
    subparsers.add_parser("self-test")
    for name in ("snapshot", "verify"):
        command = subparsers.add_parser(name)
        command.add_argument("--root", type=Path, required=True)
        command.add_argument("--manifest", type=Path, required=True)
    args = parser.parse_args()
    try:
        if args.command == "self-test":
            self_test()
            return 0
        if args.command == "snapshot":
            snapshot(args.root, args.manifest)
            return 0
        return 0 if verify(args.root, args.manifest) else 1
    except (OSError, ValueError, json.JSONDecodeError) as error:
        print(f"P14 RTL output guard error: {error}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
