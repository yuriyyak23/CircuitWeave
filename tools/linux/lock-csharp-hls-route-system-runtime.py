#!/usr/bin/env python3
"""Create the byte-only route lock from a verified acquired Ubuntu runtime."""

import argparse
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import sys
import tempfile


_PUBLISHER_PATH = Path(__file__).with_name("publish-csharp-hls-generator-route-runtime.py")
_PUBLISHER_SPEC = importlib.util.spec_from_file_location("cwhls_route_system_lock_publisher", _PUBLISHER_PATH)
_PUBLISHER = importlib.util.module_from_spec(_PUBLISHER_SPEC)
_PUBLISHER_SPEC.loader.exec_module(_PUBLISHER)


def publish_lock(manifest: Path, source_evidence: Path, acquired_runtime: Path,
                 output: Path, python_runtime: Path) -> dict:
    """Verify all acquired inputs and atomically publish the route component lock."""
    manifest_path = manifest.resolve(strict=True)
    evidence_path = source_evidence.resolve(strict=True)
    runtime_input = acquired_runtime
    if runtime_input.is_symlink():
        raise ValueError("acquired system runtime root must not be a symlink")
    runtime = runtime_input.resolve(strict=True)
    if not runtime.is_dir():
        raise ValueError("acquired system runtime must be a directory")
    if python_runtime.is_symlink():
        raise ValueError("Python runtime root must not be a symlink")
    python_root = python_runtime.resolve(strict=True)
    if not python_root.is_dir() or python_root == runtime or python_root in runtime.parents or runtime in python_root.parents:
        raise ValueError("Python runtime must be a separate real directory")
    if not output.is_absolute():
        raise ValueError("output lock path must be absolute")
    parent = output.parent.resolve(strict=True)
    destination = parent / output.name
    if destination.exists() or destination.is_symlink():
        raise ValueError("output lock already exists; refusing replacement")
    if destination == runtime or destination in runtime.parents or runtime in destination.parents:
        raise ValueError("output lock must be outside the acquired runtime tree")
    if destination == evidence_path or destination == manifest_path:
        raise ValueError("output lock must not replace an input artifact")

    inventory: list[dict] = []
    _manifest_doc, receipt, manifest_bytes, receipt_bytes = _PUBLISHER.verify_system_acquisition(
        manifest_path, runtime, evidence_path, verified_inventory_out=inventory)
    if not inventory or len(inventory) != receipt["fileCount"]:
        raise ValueError("verified package inventory is empty or differs from its receipt")
    inventory_by_path = {row["path"]: row for row in inventory}
    python_rows = _PUBLISHER.python_rows(python_root)
    _PUBLISHER.verify_python_route_mode_policy(python_rows)
    _PUBLISHER.verify_python_package_coverage(python_rows, inventory)
    python_paths = {row[0] for row in python_rows}
    if len(python_paths) != len(python_rows):
        raise ValueError("Python runtime contains duplicate package paths")
    inventory.sort(key=lambda item: item["path"].encode("utf-8"))
    rows = []
    total = 0
    for item in inventory:
        relative = item.get("path")
        size = item.get("bytes")
        digest = item.get("sha256")
        if (not isinstance(relative, str) or relative.startswith("/") or
                any(part in ("", ".", "..") for part in relative.split("/")) or
                not isinstance(size, int) or isinstance(size, bool) or size < 0 or
                not isinstance(digest, str) or len(digest) != 64 or
                any(character not in "0123456789abcdef" for character in digest) or
                any(part in ("", ".", "..") for part in relative.split("/"))):
            raise ValueError("verified package inventory contains an invalid or unordered path row")
        if relative in python_paths:
            matched = inventory_by_path[relative]
            if size != matched["bytes"] or digest != matched["sha256"]:
                raise ValueError("Python runtime bytes changed after package coverage verification")
            continue
        total += size
        rows.append({"path": _PUBLISHER.encode_portable_posix_path(relative),
                     "length": size, "sha256": digest})
    python_total = sum(row[2] for row in python_rows)
    if total + python_total != receipt["totalBytes"]:
        raise ValueError("system and Python locks do not partition the verified package inventory")
    rows.sort(key=lambda row: row["path"].encode("utf-8"))

    lock_bytes = (json.dumps(rows, ensure_ascii=False, separators=(",", ":")) + "\n").encode("utf-8")
    if len(lock_bytes) > _PUBLISHER.MAX_LOCK_BYTES:
        raise ValueError("system runtime lock exceeds the route lock byte bound")
    descriptor, temporary_name = tempfile.mkstemp(prefix=destination.name + ".", suffix=".tmp", dir=parent)
    temporary = Path(temporary_name)
    try:
        with os.fdopen(descriptor, "wb") as stream:
            stream.write(lock_bytes)
            stream.flush()
            os.fsync(stream.fileno())
        # Hard-link publication is atomic and fails if another process created the destination.
        os.link(temporary, destination)
        directory_fd = os.open(parent, os.O_RDONLY)
        try:
            os.fsync(directory_fd)
        finally:
            os.close(directory_fd)
    finally:
        temporary.unlink(missing_ok=True)
    return {
        "status": "Published",
        "lockFilePath": str(destination),
        "lockSha256": hashlib.sha256(lock_bytes).hexdigest(),
        "fileCount": len(rows),
        "totalBytes": total,
        "manifestSha256": hashlib.sha256(manifest_bytes).hexdigest(),
        "receiptSha256": hashlib.sha256(receipt_bytes).hexdigest(),
        "sourceEvidenceSha256": receipt.get("sourceEvidenceSha256"),
        "sourceSnapshotSha256": receipt.get("sourceSnapshotSha256"),
    }


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--manifest", required=True, type=Path)
    parser.add_argument("--source-evidence", required=True, type=Path)
    parser.add_argument("--acquired-runtime", required=True, type=Path)
    parser.add_argument("--python-runtime", required=True, type=Path)
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    try:
        result = publish_lock(args.manifest, args.source_evidence, args.acquired_runtime, args.output,
                              args.python_runtime)
        print(json.dumps(result, separators=(",", ":")))
        return 0
    except (OSError, ValueError, TypeError, KeyError, json.JSONDecodeError,
            _PUBLISHER.subprocess.SubprocessError) as error:
        print(json.dumps({"status": "Refused", "code": "CWHLS4006", "message": str(error)},
                         separators=(",", ":")), file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
