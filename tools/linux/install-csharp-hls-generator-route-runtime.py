#!/usr/bin/env python3
"""Verify and install an already composed C# HLS generator-route runtime bundle."""

import argparse
import ctypes
import errno
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import re
import stat
import sys
import tempfile

SCHEMA = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v1"
LOCK_NAME = "csharp-hls-generator-route-runtime-lock.json"
MAX_FILES = 10_000
MAX_FILE_BYTES = 512 * 1024 * 1024
MAX_TOTAL_BYTES = 8 * 1024 * 1024 * 1024
MAX_LOCK_BYTES = 8 * 1024 * 1024
SHA = re.compile(r"\A[0-9a-fA-F]{64}\Z")
RELATIVE = re.compile(r"\A[A-Za-z0-9._+-]+(?:/[A-Za-z0-9._+-]+)*\Z")


def digest(path: Path) -> str:
    value = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            value.update(chunk)
    return value.hexdigest()


def require_no_symlink_components(path: Path, description: str) -> Path:
    absolute = path.absolute()
    current = Path(absolute.anchor)
    for component in absolute.parts[1:]:
        current = current / component
        info = current.lstat()
        reparse = getattr(stat, "FILE_ATTRIBUTE_REPARSE_POINT", 0)
        if stat.S_ISLNK(info.st_mode) or (reparse and getattr(info, "st_file_attributes", 0) & reparse):
            raise ValueError(f"{description} path contains a symlink or reparse point: {current}")
    return absolute


def rename_noreplace(source: Path, destination: Path):
    if sys.platform.startswith("linux"):
        libc = ctypes.CDLL(None, use_errno=True)
        renameat2 = getattr(libc, "renameat2", None)
        if renameat2 is None:
            raise RuntimeError("atomic no-replace publication requires Linux renameat2")
        renameat2.argtypes = [ctypes.c_int, ctypes.c_char_p, ctypes.c_int, ctypes.c_char_p, ctypes.c_uint]
        renameat2.restype = ctypes.c_int
        result = renameat2(-100, os.fsencode(source), -100, os.fsencode(destination), 1)  # AT_FDCWD, RENAME_NOREPLACE
        if result != 0:
            error = ctypes.get_errno()
            raise OSError(error, os.strerror(error), str(destination))
        return
    if os.name == "nt":
        # MoveFile semantics used by os.rename fail if any destination already exists.
        os.rename(source, destination)
        return
    raise RuntimeError("atomic no-replace publication is supported only on Linux and Windows")


def unique_object(pairs):
    value = {}
    for key, item in pairs:
        if key in value:
            raise ValueError(f"duplicate JSON property: {key}")
        value[key] = item
    return value


def verify(runtime: Path, lock_path: Path, expected_lock_sha: str):
    if not SHA.fullmatch(expected_lock_sha):
        raise ValueError("--lock-sha256 must contain exactly 64 hexadecimal digits")
    lock_info = lock_path.lstat()
    if not stat.S_ISREG(lock_info.st_mode) or lock_info.st_size < 1 or lock_info.st_size > MAX_LOCK_BYTES:
        raise ValueError("runtime lock must be a bounded regular file")
    lock_bytes = lock_path.read_bytes()
    if hashlib.sha256(lock_bytes).hexdigest().lower() != expected_lock_sha.lower():
        raise ValueError("runtime lock external SHA-256 does not match")
    doc = json.loads(lock_bytes, object_pairs_hook=unique_object)
    expected_fields = {"schema", "runtime", "rid", "sourceSnapshotSha256", "fileCount", "totalBytes", "files"}
    if (not isinstance(doc, dict) or set(doc) != expected_fields or doc.get("schema") != SCHEMA or
            doc.get("runtime") != "csharp-hls-generator-route-runtime" or doc.get("rid") != "linux-x64" or
            not isinstance(doc.get("sourceSnapshotSha256"), str) or
            not SHA.fullmatch(doc["sourceSnapshotSha256"])):
        raise ValueError("unsupported generator-route runtime lock contract")
    rows = doc["files"]
    if not isinstance(rows, list) or not rows or len(rows) > MAX_FILES or doc["fileCount"] != len(rows):
        raise ValueError("runtime lock file count is invalid")
    if not runtime.is_dir() or runtime.is_symlink():
        raise ValueError("runtime root must be a real directory")
    files = set()
    total = 0
    previous = ""
    for row in rows:
        if not isinstance(row, dict) or set(row) != {"path", "bytes", "sha256", "executable"}:
            raise ValueError("runtime lock entry fields are invalid")
        relative, size, sha, executable = row["path"], row["bytes"], row["sha256"], row["executable"]
        if (not isinstance(relative, str) or not RELATIVE.fullmatch(relative) or
                any(part in ("", ".", "..") for part in PurePosixPath(relative).parts) or
                (previous and relative <= previous) or relative in files or
                not isinstance(size, int) or isinstance(size, bool) or not 0 <= size <= MAX_FILE_BYTES or
                not isinstance(sha, str) or not SHA.fullmatch(sha) or not isinstance(executable, bool)):
            raise ValueError("runtime lock contains an invalid or unsorted file entry")
        previous = relative
        files.add(relative)
        total += size
        if total > MAX_TOTAL_BYTES:
            raise ValueError("runtime closure exceeds its aggregate byte bound")
        path = runtime.joinpath(*PurePosixPath(relative).parts)
        info = path.lstat()
        if not stat.S_ISREG(info.st_mode) or info.st_size != size or digest(path) != sha.lower():
            raise ValueError(f"runtime file differs from its lock: {relative}")
    if doc["totalBytes"] != total:
        raise ValueError("runtime lock aggregate byte count is invalid")
    actual = set()
    for current, directories, names in os.walk(runtime, followlinks=False):
        current_path = Path(current)
        for name in directories:
            if (current_path / name).is_symlink():
                raise ValueError(f"runtime contains a directory symlink: {current_path / name}")
        for name in names:
            path = current_path / name
            if not stat.S_ISREG(path.lstat().st_mode):
                raise ValueError(f"runtime contains a non-regular file: {path}")
            actual.add(path.relative_to(runtime).as_posix())
    if actual != files:
        extra, missing = sorted(actual - files), sorted(files - actual)
        raise ValueError(f"runtime closure differs from lock (extra={extra[:3]}, missing={missing[:3]})")
    return lock_bytes, rows, doc


def copy_verified(source: Path, target: Path, expected_bytes: int, expected_sha: str):
    digest_value = hashlib.sha256()
    copied = 0
    with source.open("rb") as input_stream, target.open("xb") as output_stream:
        for chunk in iter(lambda: input_stream.read(1024 * 1024), b""):
            copied += len(chunk)
            if copied > expected_bytes:
                raise ValueError(f"runtime file grew while installing: {source}")
            digest_value.update(chunk)
            output_stream.write(chunk)
    if copied != expected_bytes or digest_value.hexdigest() != expected_sha.lower():
        raise ValueError(f"runtime file changed while installing: {source}")


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--runtime-dir", type=Path, required=True)
    parser.add_argument("--lock-file", type=Path, required=True)
    parser.add_argument("--lock-sha256", required=True, help="out-of-band SHA-256 for the exact lock bytes")
    parser.add_argument("--install-dir", type=Path, required=True, help="new destination directory")
    args = parser.parse_args()
    try:
        runtime_input = require_no_symlink_components(args.runtime_dir, "runtime")
        lock_input = require_no_symlink_components(args.lock_file, "lock")
        runtime = runtime_input.resolve(strict=True)
        lock_path = lock_input.resolve(strict=True)
        destination = args.install_dir
        if not destination.is_absolute():
            raise ValueError("--install-dir must be absolute")
        parent = destination.parent.resolve(strict=True)
        destination = parent / destination.name
        if destination.exists() or destination.is_symlink():
            raise ValueError("install destination must be new")
        if destination == runtime or destination in runtime.parents or runtime in destination.parents:
            raise ValueError("install destination must not overlap the source runtime")
        lock_bytes, rows, doc = verify(runtime, lock_path, args.lock_sha256)
        with tempfile.TemporaryDirectory(prefix="cwhls-install-", dir=parent) as temporary:
            stage = Path(temporary) / "bundle"
            staged_runtime = stage / "runtime"
            staged_runtime.mkdir(parents=True)
            for row in rows:
                relative = PurePosixPath(row["path"])
                source = runtime.joinpath(*relative.parts)
                target = staged_runtime.joinpath(*relative.parts)
                target.parent.mkdir(parents=True, exist_ok=True)
                copy_verified(source, target, row["bytes"], row["sha256"])
                os.chmod(target, 0o755 if row["executable"] else 0o644)
            (stage / LOCK_NAME).write_bytes(lock_bytes)
            for directory in sorted((p for p in staged_runtime.rglob("*") if p.is_dir()),
                                    key=lambda p: len(p.parts), reverse=True):
                os.chmod(directory, 0o755)
            os.chmod(staged_runtime, 0o755)
            rename_noreplace(stage, destination)
        print(json.dumps({"status": "Installed", "bundleDirectory": str(destination),
                          "runtimeDirectory": str(destination / "runtime"),
                          "lockFilePath": str(destination / LOCK_NAME),
                          "lockFileSha256": hashlib.sha256(lock_bytes).hexdigest(),
                          "sourceSnapshotSha256": doc["sourceSnapshotSha256"],
                          "fileCount": doc["fileCount"], "totalBytes": doc["totalBytes"]}, separators=(",", ":")))
        return 0
    except (OSError, ValueError, TypeError, KeyError, json.JSONDecodeError) as error:
        print(json.dumps({"status": "Refused", "code": "CWHLS4004", "message": str(error)},
                         separators=(",", ":")), file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
