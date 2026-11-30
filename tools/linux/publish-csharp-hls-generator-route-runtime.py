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

SCHEMA = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v2"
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


def load_json_with_sha(path: Path):
    info = path.lstat()
    if not stat.S_ISREG(info.st_mode) or info.st_size < 1 or info.st_size > MAX_LOCK_BYTES:
        raise ValueError(f"component lock is not a bounded regular file: {path}")
    data = path.read_bytes()
    if len(data) != info.st_size:
        raise ValueError(f"component lock changed while being read: {path}")
    return json.loads(data.decode("utf-8"), object_pairs_hook=unique_object), hashlib.sha256(data).hexdigest()


def component_rows(root: Path, lock_path: Path, kind: str):
    doc, lock_sha = load_json_with_sha(lock_path)
    if kind == "core":
        if (doc.get("schema") != "circuitweave.csharp-hls-runtime-lock/v1" or
                doc.get("rid") != "linux-x64" or doc.get("selfContained") is not True or
                not isinstance(doc.get("sourceHead"), str) or len(doc["sourceHead"]) != 40 or
                any(ch not in "0123456789abcdefABCDEF" for ch in doc["sourceHead"]) or
                not isinstance(doc.get("sourceSnapshotSha256"), str) or len(doc["sourceSnapshotSha256"]) != 64 or
                any(ch not in "0123456789abcdefABCDEF" for ch in doc["sourceSnapshotSha256"])):
            raise ValueError("Core producer lock schema or identity is unsupported")
        rows = doc.get("files")
        if doc.get("fileCount") != len(rows or []) or doc.get("totalBytes") != sum(row["bytes"] for row in rows or []):
            raise ValueError("Core producer lock counters mismatch")
    elif kind == "capture":
        if (doc.get("schema") != "circuitweave.csharp-hls-capture-runtime-lock/v3" or
                doc.get("rid") != "linux-x64" or doc.get("sdkVersion") != "11.0.100"):
            raise ValueError("Capture SDK lock v3 or SDK version is unsupported")
        acquisition = doc.get("acquisition")
        if (not isinstance(acquisition, dict) or
                acquisition.get("schema") != "circuitweave.csharp-hls-capture-runtime-acquisition/v2" or
                any(not isinstance(acquisition.get(name), str) or len(acquisition[name]) != 64 or
                    any(ch not in "0123456789abcdefABCDEF" for ch in acquisition[name])
                    for name in ("receiptSha256", "manifestSha256", "treeSha256"))):
            raise ValueError("Capture SDK lock acquisition receipt identities are missing or malformed")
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
    previous = ""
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
        if previous and relative <= previous:
            raise ValueError(f"{kind} component lock entries are not ordered by portable path")
        previous = relative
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
    return mapped, doc.get("sourceSnapshotSha256") if kind == "core" else None, lock_sha, doc


def producer_image_sha256(core_rows, source_snapshot: str) -> str:
    if not any(row[0] == "CircuitWeave.Cli" for row in core_rows):
        raise ValueError("Core producer lock is missing the CircuitWeave.Cli apphost")
    inventory = "\n".join(relative + "\t" + str(size) + "\t" + digest
                          for relative, _source, size, digest, _executable in sorted(core_rows, key=lambda row: row[0]))
    payload = ("circuitweave-csharp-hls-producer-image/v1\n" + source_snapshot.upper() + "\n" + inventory + "\n")
    return hashlib.sha256(payload.encode("utf-8")).hexdigest()


def python_closure_sha256(rows) -> str:
    inventory = [{"path": relative, "bytes": size, "sha256": digest}
                 for relative, _source, size, digest, _executable in sorted(rows, key=lambda row: row[0])]
    return hashlib.sha256(json.dumps(inventory, ensure_ascii=False, separators=(",", ":")).encode("utf-8")).hexdigest()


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


def rename_noreplace(source: Path, destination: Path):
    if sys.platform.startswith("linux"):
        import ctypes
        libc = ctypes.CDLL(None, use_errno=True)
        renameat2 = getattr(libc, "renameat2", None)
        if renameat2 is None:
            raise RuntimeError("atomic bundle publication requires Linux renameat2")
        renameat2.argtypes = [ctypes.c_int, ctypes.c_char_p, ctypes.c_int, ctypes.c_char_p, ctypes.c_uint]
        renameat2.restype = ctypes.c_int
        if renameat2(-100, os.fsencode(source), -100, os.fsencode(destination), 1) != 0:
            error = ctypes.get_errno()
            raise OSError(error, os.strerror(error), str(destination))
        return
    if os.name == "nt":
        os.rename(source, destination)
        return
    raise RuntimeError("atomic no-replace bundle publication is supported only on Linux and Windows")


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
        if (not staging_parent.is_dir() or staging_parent.drive.lower() != parent.drive.lower() or
                os.stat(staging_parent).st_dev != os.stat(parent).st_dev):
            raise ValueError("staging parent must exist on the same volume as the final bundle")
        if destination.exists() or any(destination == root or destination in root.parents or root in destination.parents
                                       for root in roots):
            raise ValueError("bundle destination must be new and separate from every input tree")
        core_rows, source_snapshot, core_lock_sha, core_doc = component_rows(
            roots[0], args.core_lock.resolve(strict=True), "core")
        if not isinstance(source_snapshot, str) or len(source_snapshot) != 64 or any(
                ch not in "0123456789abcdefABCDEF" for ch in source_snapshot):
            raise ValueError("Core source snapshot SHA-256 is malformed")
        capture_rows, _, capture_lock_sha, capture_doc = component_rows(
            roots[1], args.capture_lock.resolve(strict=True), "capture")
        system_rows, _, system_lock_sha, _system_doc = component_rows(
            roots[2], args.system_lock.resolve(strict=True), "system")
        py_rows = python_rows(roots[3])
        mapped = [("core/" + rel, src, size, digest, executable) for rel, src, size, digest, executable in core_rows]
        mapped += [("capture/dotnet/" + rel, src, size, digest, executable) for rel, src, size, digest, executable in capture_rows]
        mapped += [(rel, src, size, digest, executable) for rel, src, size, digest, executable in system_rows]
        mapped += [(rel, src, size, digest, executable) for rel, src, size, digest, executable in py_rows]
        source_head = core_doc["sourceHead"].lower()
        producer_image = producer_image_sha256(core_rows, source_snapshot)
        acquisition = capture_doc["acquisition"]
        component_pins = {
            "core": {"lockSha256": core_lock_sha, "sourceHead": source_head,
                     "sourceSnapshotSha256": source_snapshot.lower()},
            "capture": {"lockSha256": capture_lock_sha, "sdkVersion": capture_doc["sdkVersion"],
                        "acquisitionReceiptSha256": acquisition["receiptSha256"],
                        "manifestSha256": acquisition["manifestSha256"],
                        "treeSha256": acquisition["treeSha256"]},
            "system": {"lockSha256": system_lock_sha},
            "python": {"closureSha256": python_closure_sha256(py_rows),
                       "filePaths": [row[0] for row in sorted(py_rows, key=lambda row: row[0])]},
        }
        with tempfile.TemporaryDirectory(prefix="cwhls-", dir=staging_parent) as temporary:
            bundle_stage = Path(temporary) / "bundle"
            runtime_stage = bundle_stage / "runtime"
            runtime_stage.mkdir(parents=True)
            files, total = copy_locked(runtime_stage, mapped)
            entries = sorted(files.values(), key=lambda row: row["path"].encode("utf-8"))
            lock = {"schema": SCHEMA, "runtime": "csharp-hls-generator-route-runtime", "rid": "linux-x64",
                    "sourceHead": source_head, "sourceSnapshotSha256": source_snapshot.lower(),
                    "producerImageSha256": producer_image, "components": component_pins,
                    "fileCount": len(entries),
                    "totalBytes": total, "files": entries}
            lock_bytes = (json.dumps(lock, ensure_ascii=False, separators=(",", ":")) + "\n").encode("utf-8")
            if len(lock_bytes) > MAX_LOCK_BYTES:
                raise ValueError("composed runtime lock exceeds its 8 MiB bound")
            lock_target = bundle_stage / "csharp-hls-generator-route-runtime-lock.json"
            lock_target.write_bytes(lock_bytes)
            rename_noreplace(bundle_stage, destination)
            print(json.dumps({"status": "Published", "bundleDirectory": str(destination),
                "runtimeDirectory": str(destination / "runtime"),
                "lockFilePath": str(destination / "csharp-hls-generator-route-runtime-lock.json"),
                "lockFileSha256": hashlib.sha256(lock_bytes).hexdigest(),
                "sourceHead": source_head, "sourceSnapshotSha256": source_snapshot.lower(),
                "producerImageSha256": producer_image, "fileCount": len(entries), "totalBytes": total},
                separators=(",", ":")))
        return 0
    except (OSError, ValueError, KeyError, TypeError, json.JSONDecodeError) as error:
        print(json.dumps({"status": "Refused", "code": "CWHLS4003", "message": str(error)},
                         separators=(",", ":")), file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
