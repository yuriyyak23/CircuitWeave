#!/usr/bin/env python3
"""Compose the exact Core, capture SDK and Linux host closure used by Studio's generator route."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import stat
import sys
import tempfile

SCHEMA = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v1"
MAX_FILES = 10_000
MAX_FILE_BYTES = 512 * 1024 * 1024
MAX_TOTAL_BYTES = 8 * 1024 * 1024 * 1024
MAX_LOCK_BYTES = 8 * 1024 * 1024
EXECUTABLES = {
    "usr/bin/python3", "capture/dotnet/dotnet", "usr/bin/bwrap",
    "usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2", "usr/bin/dash", "usr/bin/cw-cgroup-dir",
    "usr/bin/systemctl",
    "core/tools/linux/run-csharp-hls-generator-observe.py",
}
REQUIRED = EXECUTABLES | {
    "usr/lib/x86_64-linux-gnu/libsystemd-shared-259.so",
    "usr/lib/x86_64-linux-gnu/libcrypt.so.1",
    "core/CircuitWeave.Cli.dll", "core/tools/linux/run-csharp-hls-generator-route.py",
    "core/tools/linux/run-csharp-hls-generator-observe.py",
}
SYSTEM_RUNTIME_PATHS = frozenset(path for path in REQUIRED if path.startswith("usr/"))


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def unique_object(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError(f"duplicate JSON property: {key}")
        result[key] = value
    return result


def load_json(path: Path):
    info = path.lstat()
    if not stat.S_ISREG(info.st_mode) or info.st_size < 1 or info.st_size > MAX_LOCK_BYTES:
        raise ValueError(f"component lock is not a bounded regular file: {path}")
    return json.loads(path.read_text(encoding="utf-8"), object_pairs_hook=unique_object)


def component_rows(root: Path, lock_path: Path, kind: str):
    doc = load_json(lock_path)
    if kind == "core":
        if (doc.get("schema") != "circuitweave.csharp-hls-runtime-lock/v1" or
                doc.get("rid") != "linux-x64" or doc.get("selfContained") is not True or
                not isinstance(doc.get("sourceSnapshotSha256"), str)):
            raise ValueError("Core producer lock schema or identity is unsupported")
        rows = doc.get("files")
        if doc.get("fileCount") != len(rows or []) or doc.get("totalBytes") != sum(row["bytes"] for row in rows or []):
            raise ValueError("Core producer lock counters mismatch")
    elif kind == "capture":
        if (doc.get("schema") not in ("circuitweave.csharp-hls-capture-runtime-lock/v2",
                                       "circuitweave.csharp-hls-capture-runtime-lock/v3") or
                doc.get("rid") != "linux-x64" or doc.get("sdkVersion") != "11.0.100"):
            raise ValueError("Capture SDK lock schema or SDK version is unsupported")
        rows = doc.get("files")
        if doc.get("fileCount") != len(rows or []) or doc.get("totalBytes") != sum(row["bytes"] for row in rows or []):
            raise ValueError("Capture SDK lock counters mismatch")
    elif kind == "system":
        if not isinstance(doc, list):
            raise ValueError("System runtime lock must be the pinned file-entry array")
        rows = doc
    else:
        raise ValueError("unknown component type")

    mapped = []
    seen = set()
    for row in rows:
        if kind == "system":
            relative, size = row.get("path"), row.get("length")
        else:
            relative, size = row.get("path"), row.get("bytes")
        digest = row.get("sha256")
        if (not isinstance(relative, str) or relative.startswith("/") or "\\" in relative or
                any(part in ("", ".", "..") for part in relative.split("/")) or
                not isinstance(size, int) or isinstance(size, bool) or size < 0 or size > MAX_FILE_BYTES or
                not isinstance(digest, str) or len(digest) != 64 or
                any(ch not in "0123456789abcdefABCDEF" for ch in digest) or relative in seen):
            raise ValueError(f"invalid or duplicate {kind} lock entry")
        seen.add(relative)
        source = root.joinpath(*relative.split("/"))
        info = source.lstat()
        if not stat.S_ISREG(info.st_mode) or info.st_size != size or sha256(source) != digest.lower():
            raise ValueError(f"stale or non-regular {kind} input: {relative}")
        if kind == "capture":
            executable = row.get("executable")
            if not isinstance(executable, bool):
                raise ValueError("capture SDK executable marker is malformed")
        elif kind == "core":
            executable = False
        else:
            executable = False
        mapped.append((relative, source, size, digest.lower(), executable))
    return mapped, doc.get("sourceSnapshotSha256") if kind == "core" else None


def python_rows(root: Path):
    if not root.is_dir() or root.is_symlink():
        raise ValueError("Python runtime root must be a real directory")
    result = []
    for current, directories, names in os.walk(root, followlinks=False):
        directories.sort()
        names.sort()
        current_path = Path(current)
        for directory in directories:
            if (current_path / directory).is_symlink():
                raise ValueError(f"Python runtime contains a directory symlink: {current_path / directory}")
        for name in names:
            path = current_path / name
            info = path.lstat()
            if not stat.S_ISREG(info.st_mode):
                raise ValueError(f"Python runtime contains a non-regular file: {path}")
            relative = path.relative_to(root).as_posix()
            result.append((relative, path, info.st_size, sha256(path), relative == "usr/bin/python3"))
    if not any(row[0] == "usr/bin/python3" for row in result):
        raise ValueError("Python runtime is missing usr/bin/python3")
    return result


def copy_locked(stage: Path, mapped_rows):
    files = {}
    total = 0
    for relative, source, expected_size, expected_sha, executable in mapped_rows:
        path = Path(relative)
        if path.is_absolute() or any(part in ("", ".", "..") for part in path.parts):
            raise ValueError(f"unsafe composed runtime path: {relative}")
        target = stage.joinpath(*path.parts)
        target.parent.mkdir(parents=True, exist_ok=True)
        if target.exists():
            raise ValueError(f"runtime components collide at {relative}")
        digest = hashlib.sha256()
        copied = 0
        with source.open("rb") as input_stream, target.open("xb") as output_stream:
            for chunk in iter(lambda: input_stream.read(1024 * 1024), b""):
                copied += len(chunk)
                if copied > expected_size:
                    raise ValueError(f"runtime component grew during composition: {relative}")
                digest.update(chunk)
                output_stream.write(chunk)
        if copied != expected_size or digest.hexdigest() != expected_sha:
            raise ValueError(f"runtime component changed during composition: {relative}")
        os.chmod(target, 0o755 if executable or relative in EXECUTABLES else 0o644)
        files[relative] = {"path": relative, "bytes": copied, "sha256": expected_sha,
                           "executable": bool(executable or relative in EXECUTABLES)}
        total += copied
        if len(files) > MAX_FILES or copied > MAX_FILE_BYTES or total > MAX_TOTAL_BYTES:
            raise ValueError("composed generator runtime exceeds its locked size bounds")
    missing = REQUIRED - files.keys()
    if missing:
        raise ValueError("composed runtime is missing required entries: " + ", ".join(sorted(missing)))
    for directory in sorted((path for path in stage.rglob("*") if path.is_dir()), key=lambda path: len(path.parts), reverse=True):
        os.chmod(directory, 0o755)
    os.chmod(stage, 0o755)
    return files, total


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--core-runtime", type=Path, required=True)
    parser.add_argument("--core-lock", type=Path, required=True)
    parser.add_argument("--capture-runtime", type=Path, required=True,
                        help="contents of the capture lock's dotnet root")
    parser.add_argument("--capture-lock", type=Path, required=True)
    parser.add_argument("--system-runtime", type=Path, required=True)
    parser.add_argument("--system-lock", type=Path, required=True)
    parser.add_argument("--python-runtime", type=Path, required=True,
                        help="locked at composition time; root contains usr/bin/python3 and its stdlib")
    parser.add_argument("--bundle-dir", type=Path, required=True)
    parser.add_argument("--staging-parent", type=Path,
                        help="short existing same-volume directory used to avoid Windows MAX_PATH during composition")
    args = parser.parse_args()
    try:
        roots = [path.resolve(strict=True) for path in (args.core_runtime, args.capture_runtime,
                 args.system_runtime, args.python_runtime)]
        if any(not root.is_dir() for root in roots):
            raise ValueError("all runtime component roots must be existing directories")
        destination = args.bundle_dir
        if not destination.is_absolute():
            raise ValueError("--bundle-dir must be absolute")
        parent = destination.parent.resolve(strict=True)
        destination = parent / destination.name
        staging_parent = (args.staging_parent.resolve(strict=True) if args.staging_parent else parent)
        if not staging_parent.is_dir() or staging_parent.drive.lower() != parent.drive.lower():
            raise ValueError("staging parent must exist on the same volume as the final bundle")
        if destination.exists() or any(destination == root or destination in root.parents or root in destination.parents
                                       for root in roots):
            raise ValueError("bundle destination must be new and separate from every input tree")
        core_rows, source_snapshot = component_rows(roots[0], args.core_lock.resolve(strict=True), "core")
        if not isinstance(source_snapshot, str) or len(source_snapshot) != 64 or any(
                ch not in "0123456789abcdefABCDEF" for ch in source_snapshot):
            raise ValueError("Core source snapshot SHA-256 is malformed")
        capture_rows, _ = component_rows(roots[1], args.capture_lock.resolve(strict=True), "capture")
        system_rows, _ = component_rows(roots[2], args.system_lock.resolve(strict=True), "system")
        py_rows = python_rows(roots[3])
        mapped = [("core/" + rel, src, size, digest, executable) for rel, src, size, digest, executable in core_rows]
        mapped += [("capture/dotnet/" + rel, src, size, digest, executable) for rel, src, size, digest, executable in capture_rows]
        mapped += [(rel, src, size, digest, executable) for rel, src, size, digest, executable in system_rows]
        mapped += [(rel, src, size, digest, executable) for rel, src, size, digest, executable in py_rows]
        with tempfile.TemporaryDirectory(prefix="cwhls-", dir=staging_parent) as temporary:
            lock_target = parent / (destination.name + ".lock.json")
            if lock_target.exists():
                raise ValueError("composed runtime lock output already exists")
            stage = Path(temporary) / "runtime"
            stage.mkdir()
            files, total = copy_locked(stage, mapped)
            entries = sorted(files.values(), key=lambda row: row["path"].encode("utf-8"))
            lock = {"schema": SCHEMA, "runtime": "csharp-hls-generator-route-runtime", "rid": "linux-x64",
                    "sourceSnapshotSha256": source_snapshot, "fileCount": len(entries),
                    "totalBytes": total, "files": entries}
            lock_bytes = (json.dumps(lock, ensure_ascii=False, separators=(",", ":")) + "\n").encode("utf-8")
            if len(lock_bytes) > MAX_LOCK_BYTES:
                raise ValueError("composed runtime lock exceeds its 8 MiB bound")
            lock_stage = Path(temporary) / "csharp-hls-generator-route-runtime-lock.json"
            lock_stage.write_bytes(lock_bytes)
            os.replace(stage, destination)
            os.replace(lock_stage, lock_target)
            print(json.dumps({"status": "Published", "runtimeDirectory": str(destination),
                "lockFilePath": str(lock_target), "lockFileSha256": hashlib.sha256(lock_bytes).hexdigest(),
                "sourceSnapshotSha256": source_snapshot, "fileCount": len(entries), "totalBytes": total},
                separators=(",", ":")))
        return 0
    except (OSError, ValueError, KeyError, TypeError, json.JSONDecodeError) as error:
        print(json.dumps({"status": "Refused", "code": "CWHLS4003", "message": str(error)},
                         separators=(",", ":")), file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
