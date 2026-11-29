#!/usr/bin/env python3
"""Extend a locked WSL system runtime with the systemd client used by host attestation."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import stat
import sys
import tempfile

MAX_FILES = 10_000
MAX_FILE_BYTES = 512 * 1024 * 1024
MAX_TOTAL_BYTES = 8 * 1024 * 1024 * 1024
EXTRAS = {
    "usr/bin/systemctl": "systemctl",
    "usr/lib/x86_64-linux-gnu/libsystemd-shared-259.so": "systemd_shared_library",
    "usr/lib/x86_64-linux-gnu/libcrypt.so.1": "crypt_library",
}


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def copy_entry(source: Path, target: Path, expected_length: int | None = None,
               expected_sha: str | None = None, executable: bool = False):
    info = source.lstat()
    if not stat.S_ISREG(info.st_mode) or info.st_size > MAX_FILE_BYTES:
        raise ValueError(f"runtime entry is not a bounded regular file: {source}")
    length = 0
    digest = hashlib.sha256()
    target.parent.mkdir(parents=True, exist_ok=True)
    with source.open("rb") as input_stream, target.open("xb") as output_stream:
        for chunk in iter(lambda: input_stream.read(1024 * 1024), b""):
            length += len(chunk)
            if length > info.st_size or length > MAX_FILE_BYTES:
                raise ValueError(f"runtime entry grew while copying: {source}")
            digest.update(chunk)
            output_stream.write(chunk)
    actual = digest.hexdigest()
    if length != info.st_size or (expected_length is not None and length != expected_length) or (
            expected_sha is not None and actual != expected_sha):
        raise ValueError(f"runtime entry changed while copying: {source}")
    os.chmod(target, 0o755 if executable else 0o644)
    return {"path": target.name, "length": length, "sha256": actual}


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--system-runtime", type=Path, required=True)
    parser.add_argument("--system-lock", type=Path, required=True)
    parser.add_argument("--systemctl", type=Path, required=True)
    parser.add_argument("--systemd-shared-library", type=Path, required=True)
    parser.add_argument("--crypt-library", type=Path, required=True)
    parser.add_argument("--bundle-dir", type=Path, required=True)
    parser.add_argument("--lock-file", type=Path, required=True)
    args = parser.parse_args()
    try:
        root = args.system_runtime.resolve(strict=True)
        lock_path = args.system_lock.resolve(strict=True)
        destination = args.bundle_dir
        lock_output = args.lock_file
        if not destination.is_absolute() or not lock_output.is_absolute():
            raise ValueError("output paths must be absolute")
        parent = destination.parent.resolve(strict=True)
        if destination.exists() or destination.is_symlink() or lock_output.exists() or lock_output.is_symlink():
            raise ValueError("runtime and lock outputs must be new")
        if destination.parent.resolve(strict=True) != lock_output.parent.resolve(strict=True):
            raise ValueError("runtime and lock outputs must share a parent")

        rows = json.loads(lock_path.read_text(encoding="utf-8"))
        if not isinstance(rows, list) or not rows or len(rows) > MAX_FILES:
            raise ValueError("base system lock must be a bounded file-entry array")
        by_path = {}
        for row in rows:
            if not isinstance(row, dict) or set(row) != {"path", "length", "sha256"}:
                raise ValueError("base system lock entry fields are invalid")
            relative = row["path"]
            if not isinstance(relative, str) or relative.startswith("/") or "\\" in relative or any(
                    part in ("", ".", "..") for part in relative.split("/")):
                raise ValueError("base system lock contains an unsafe path")
            if relative in by_path or not isinstance(row["length"], int) or row["length"] < 0 or not isinstance(row["sha256"], str) or len(row["sha256"]) != 64:
                raise ValueError("base system lock has duplicate or malformed entries")
            by_path[relative] = row
        sources = {key: Path(getattr(args, option)).resolve(strict=True) for key, option in EXTRAS.items()}
        systemctl_bytes = sources["usr/bin/systemctl"].read_bytes()[:20]
        if systemctl_bytes[:4] != b"\x7fELF" or systemctl_bytes[4:6] != b"\x02\x01":
            raise ValueError("systemctl must be an x64 little-endian ELF binary")
        for relative in EXTRAS:
            if relative in by_path:
                raise ValueError(f"base system runtime already contains extra path: {relative}")

        rows_out = []
        with tempfile.TemporaryDirectory(prefix="cw-route-system-", dir=parent) as temporary:
            stage = Path(temporary) / "runtime"
            stage.mkdir()
            total = 0
            for relative, row in sorted(by_path.items()):
                source = root.joinpath(*relative.split("/"))
                copied = copy_entry(source, stage.joinpath(*relative.split("/")), row["length"], row["sha256"].lower())
                total += copied["length"]
                rows_out.append({"path": relative, "length": copied["length"], "sha256": copied["sha256"]})
            for relative, source in sorted(sources.items()):
                copied = copy_entry(source, stage.joinpath(*relative.split("/")), executable=relative == "usr/bin/systemctl")
                total += copied["length"]
                rows_out.append({"path": relative, "length": copied["length"], "sha256": copied["sha256"]})
            rows_out.sort(key=lambda row: row["path"].encode("utf-8"))
            if len(rows_out) > MAX_FILES or total > MAX_TOTAL_BYTES:
                raise ValueError("extended system runtime exceeds route bounds")
            lock_bytes = (json.dumps(rows_out, ensure_ascii=False, separators=(",", ":")) + "\n").encode("utf-8")
            lock_stage = Path(temporary) / "system-runtime.lock.json"
            lock_stage.write_bytes(lock_bytes)
            os.replace(stage, destination)
            os.replace(lock_stage, lock_output)
        print(json.dumps({"status": "Published", "runtimeDirectory": str(destination),
                          "lockFilePath": str(lock_output), "fileCount": len(rows_out),
                          "totalBytes": total, "lockSha256": hashlib.sha256(lock_bytes).hexdigest()},
                         separators=(",", ":")))
        return 0
    except (OSError, ValueError, TypeError, json.JSONDecodeError) as error:
        print(json.dumps({"status": "Refused", "code": "CWHLS4004", "message": str(error)},
                         separators=(",", ":")), file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
