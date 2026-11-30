#!/usr/bin/env python3
"""Generate the Studio route-profile fragment from a pinned installed bundle and host inputs."""

import argparse
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import re
import stat
import struct
import sys
import tempfile

LOCK_SCHEMA_V1 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v1"
LOCK_SCHEMA_V2 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v2"
LOCK_SCHEMA_V3 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v3"
LOCK_SCHEMA_V4 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v4"
LOCK_SCHEMA_V5 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v5"
LOCK_SCHEMA_V6 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v6"
PROFILE_SCHEMA_V1 = "circuitweave.studio.csharp-hls-generator-route-profile/v1"
PROFILE_SCHEMA_V2 = "circuitweave.studio.csharp-hls-generator-route-profile/v2"
HOST_PINS_SCHEMA_V1 = "circuitweave.csharp-hls-generator-host-pins/v1"
SHA = re.compile(r"\A[0-9a-fA-F]{64}\Z")
HOST_HELPERS = ("unshare", "sleep", "chmod", "cw-cgroup-dir", "dash", "rmdir",
                "ld-linux-x86-64.so.2")
_INSTALLER_PATH = Path(__file__).with_name("install-csharp-hls-generator-route-runtime.py")
_INSTALLER_SPEC = importlib.util.spec_from_file_location("cwhls_route_installer", _INSTALLER_PATH)
_INSTALLER = importlib.util.module_from_spec(_INSTALLER_SPEC)
_INSTALLER_SPEC.loader.exec_module(_INSTALLER)


def digest(path: Path) -> str:
    value = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            value.update(chunk)
    return value.hexdigest()


def absolute_file(value: str, label: str) -> Path:
    path = Path(value)
    if not path.is_absolute() or not path.is_file() or path.is_symlink():
        raise ValueError(f"{label} must be an existing absolute regular file")
    return path.resolve(strict=True)


def _append_entry(value, name: str, data: bytes) -> None:
    name_bytes = name.encode("utf-8", errors="strict")
    value.update(struct.pack("<q", len(name_bytes)))
    value.update(name_bytes)
    value.update(struct.pack("<q", len(data)))
    value.update(data)
    value.update(hashlib.sha256(data).digest())


def _tree_sha256(root: Path) -> str:
    digest_value = hashlib.sha256()
    _append_tree_entries(digest_value, root)
    return digest_value.hexdigest()


def _named_files_sha256(root: Path, names: tuple[str, ...]) -> str:
    digest_value = hashlib.sha256()
    for name in sorted(names):
        path = root / name
        if path.is_symlink() or not path.is_file():
            raise ValueError(f"host-pins component file is absent or linked: {path}")
        _append_entry(digest_value, name, path.read_bytes())
    return digest_value.hexdigest()


def compute_host_component_pins(runtime: Path) -> dict[str, str]:
    """Recompute v1 host-pins identities over the exact installed route tree."""
    core = runtime / "core"
    capture_runtime = runtime / "capture/dotnet"
    digest_value = hashlib.sha256()
    _append_tree_entries(digest_value, core)
    bwrap = runtime / "usr/bin/bwrap"
    if bwrap.is_symlink() or not bwrap.is_file():
        raise ValueError("route bundle bwrap is absent or linked")
    _append_entry(digest_value, "bwrap/" + bwrap.name, bwrap.read_bytes())
    # Hash the library tree directly into the same digest, then the fixed host-helper sequence.
    library_root = runtime / "usr/lib/x86_64-linux-gnu"
    # Re-run the canonical tree walk with the driver accumulator, matching the Linux host's
    # HashDriver composition (which appends rather than nesting the tree digest).
    _append_tree_entries(digest_value, library_root)
    for name in HOST_HELPERS:
        path = runtime / ("usr/lib/x86_64-linux-gnu/" + name if name == "ld-linux-x86-64.so.2" else "usr/bin/" + name)
        if path.is_symlink() or not path.is_file():
            raise ValueError(f"route bundle host helper is absent or linked: {path}")
        _append_entry(digest_value, "host-helper/" + name, path.read_bytes())
    driver = digest_value.hexdigest()
    return {
        "roslyn": _named_files_sha256(core, ("Microsoft.CodeAnalysis.CSharp.dll", "Microsoft.CodeAnalysis.dll")),
        "runtime": _tree_sha256(capture_runtime),
        "driver": driver,
    }


def _append_tree_entries(digest_value, root: Path) -> None:
    if root.is_symlink() or not root.is_dir():
        raise ValueError(f"host-pins component root is absent or linked: {root}")
    root_mode = stat.S_IMODE(root.stat(follow_symlinks=False).st_mode)
    if root_mode & 0o022:
        raise ValueError(f"host-pins component root is group/world-writable: {root}")
    entries = []
    pending = [root]
    while pending:
        directory = pending.pop()
        with os.scandir(directory) as children:
            for child in children:
                path = Path(child.path)
                entries.append(path)
                if not child.is_symlink() and child.is_dir(follow_symlinks=False):
                    pending.append(path)
                if len(entries) > 20_000:
                    raise ValueError(f"host-pins component tree exceeds the 20,000-entry limit: {root}")
    if not 1 <= len(entries) <= 20_000:
        raise ValueError(f"host-pins component tree is empty or outside limits: {root}")
    entries.sort(key=lambda item: item.relative_to(root).as_posix())
    for path in entries:
        relative = path.relative_to(root).as_posix()
        info = path.lstat()
        mode = stat.S_IMODE(info.st_mode)
        is_link = stat.S_ISLNK(info.st_mode)
        if not is_link and mode & 0o022:
            raise ValueError(f"host-pins component contains group/world-writable content: {path}")
        if is_link:
            name, data = f"link/{relative}/mode={mode:x}", os.readlink(path).encode("utf-8", errors="strict")
        elif stat.S_ISDIR(info.st_mode):
            name, data = f"dir/{relative}/mode={mode:x}", b""
        elif stat.S_ISREG(info.st_mode):
            name, data = f"file/{relative}/mode={mode:x}", path.read_bytes()
        else:
            raise ValueError(f"host-pins component contains an unsupported filesystem object: {path}")
        _append_entry(digest_value, name, data)


def _read_host_pins(path: Path, runtime: Path) -> tuple[dict, str]:
    raw = path.read_bytes()
    if not 1 <= len(raw) <= 64 * 1024:
        raise ValueError("host-pins document is outside the 64 KiB limit")

    def no_duplicate_keys(pairs):
        result = {}
        for key, value in pairs:
            if key in result:
                raise ValueError("host-pins document contains duplicate JSON keys")
            result[key] = value
        return result

    pins = json.loads(raw.decode("utf-8", errors="strict"), object_pairs_hook=no_duplicate_keys)
    fields = {"schemaVersion", "roslyn", "runtime", "driver", "limits"}
    if not isinstance(pins, dict) or set(pins) != fields or pins.get("schemaVersion") != HOST_PINS_SCHEMA_V1:
        raise ValueError("host-pins document is not the exact v1 schema")
    expected = compute_host_component_pins(runtime)
    canonical = {"schemaVersion": HOST_PINS_SCHEMA_V1}
    for component in ("roslyn", "runtime", "driver"):
        value = pins.get(component)
        if not isinstance(value, dict) or set(value) != {"id", "sha256"} or value.get("id") != component or \
                not isinstance(value.get("sha256"), str) or not SHA.fullmatch(value["sha256"]) or \
                value["sha256"] != expected[component]:
            raise ValueError(f"host-pins {component} identity does not match the installed route runtime")
        canonical[component] = {"id": component, "sha256": expected[component]}
    limits = pins.get("limits")
    limit_bounds = {
        "maxCpuQuotaMicros": (1_000, 8_000_000), "maxCpuPeriodMicros": (1_000, 1_000_000),
        "maxMemoryBytes": (16 * 1024 * 1024, 8 * 1024 * 1024 * 1024), "maxProcesses": (1, 4096),
        "maxWallTimeMilliseconds": (1, 1_800_000), "maxGeneratedSourceCount": (1, 4096),
        "maxGeneratedSourceBytes": (1, 256 * 1024 * 1024), "maxOutputBytes": (1, 16 * 1024 * 1024),
    }
    if not isinstance(limits, dict) or set(limits) != set(limit_bounds):
        raise ValueError("host-pins limits do not match the exact v1 fields")
    for name, (minimum, maximum) in limit_bounds.items():
        value = limits[name]
        if isinstance(value, bool) or not isinstance(value, int) or not minimum <= value <= maximum:
            raise ValueError(f"host-pins limit is outside its reviewed bound: {name}")
    if limits["maxCpuQuotaMicros"] > limits["maxCpuPeriodMicros"] * 8:
        raise ValueError("host-pins CPU quota exceeds the reviewed eight-core ratio")
    canonical["limits"] = {name: limits[name] for name in limit_bounds}
    canonical_bytes = json.dumps(canonical, ensure_ascii=True, separators=(",", ":")).encode("utf-8")
    if raw != canonical_bytes:
        raise ValueError("host-pins document is not canonically encoded")
    return pins, hashlib.sha256(raw).hexdigest()


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--runtime-dir", required=True, type=Path)
    parser.add_argument("--lock-file", required=True, type=Path)
    parser.add_argument("--lock-sha256", required=True, help="external pin for exact installed lock bytes")
    parser.add_argument("--host-pins", required=True)
    parser.add_argument("--trusted-public-key", required=True)
    parser.add_argument("--signing-key-id", required=True)
    parser.add_argument("--distribution", choices=("Ubuntu", "Ubuntu-24.04", "Ubuntu-26.04"), required=True)
    parser.add_argument("--cgroup-root-wsl", required=True)
    parser.add_argument("--work-root-wsl", required=True)
    parser.add_argument("--budget-directory-wsl", required=True)
    parser.add_argument("--signing-key-wsl", required=True)
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    try:
        if os.name != "posix":
            raise ValueError("route host-pins verification requires POSIX file modes; run this tool inside the qualified WSL distribution")
        if not SHA.fullmatch(args.lock_sha256):
            raise ValueError("external lock SHA-256 is malformed")
        runtime = args.runtime_dir.resolve(strict=True)
        lock_path = absolute_file(str(args.lock_file), "route runtime lock")
        if not runtime.is_dir():
            raise ValueError("route runtime directory must exist")
        lock_bytes = lock_path.read_bytes()
        lock_sha = hashlib.sha256(lock_bytes).hexdigest()
        if lock_sha != args.lock_sha256.lower():
            raise ValueError("installed route runtime lock does not match the external SHA-256")
        _, _, verified_lock = _INSTALLER.verify(runtime, lock_path, args.lock_sha256)
        lock = json.loads(lock_bytes)
        if (not isinstance(lock, dict) or lock.get("schema") not in (LOCK_SCHEMA_V1, LOCK_SCHEMA_V2, LOCK_SCHEMA_V3, LOCK_SCHEMA_V4, LOCK_SCHEMA_V5, LOCK_SCHEMA_V6) or
                lock.get("runtime") != "csharp-hls-generator-route-runtime" or lock.get("rid") != "linux-x64" or
                (lock.get("schema") == LOCK_SCHEMA_V1 and
                 set(lock) != {"schema", "runtime", "rid", "sourceSnapshotSha256", "fileCount", "totalBytes", "files"}) or
                (lock.get("schema") == LOCK_SCHEMA_V2 and
                 set(lock) != {"schema", "runtime", "rid", "sourceHead", "sourceSnapshotSha256",
                               "producerImageSha256", "components", "fileCount", "totalBytes", "files"}) or
                (lock.get("schema") == LOCK_SCHEMA_V3 and
                 set(lock) != {"schema", "runtime", "rid", "sourceHead", "sourceSnapshotSha256",
                               "producerImageSha256", "components", "fileCount", "totalBytes", "files"}) or
                (lock.get("schema") == LOCK_SCHEMA_V4 and
                 set(lock) != {"schema", "runtime", "rid", "sourceHead", "sourceSnapshotSha256",
                               "producerImageSha256", "components", "fileCount", "totalBytes", "files"}) or
                (lock.get("schema") == LOCK_SCHEMA_V5 and
                 set(lock) != {"schema", "runtime", "rid", "sourceHead", "sourceSnapshotSha256",
                               "producerImageSha256", "components", "fileCount", "totalBytes", "files"}) or
                (lock.get("schema") == LOCK_SCHEMA_V6 and
                 set(lock) != {"schema", "runtime", "rid", "sourceHead", "sourceSnapshotSha256",
                               "producerImageSha256", "components", "fileCount", "totalBytes", "files"}) or
                not isinstance(lock.get("sourceSnapshotSha256"), str) or
                not SHA.fullmatch(lock["sourceSnapshotSha256"])):
            raise ValueError("route runtime lock is not the exact supported v1 contract")
        if verified_lock != lock:
            raise ValueError("route runtime lock changed during validation")
        if lock["schema"] in (LOCK_SCHEMA_V4, LOCK_SCHEMA_V5, LOCK_SCHEMA_V6):
            system = lock["components"]["system"]
            # A WSL installation created from the generic Ubuntu package is named
            # "Ubuntu" even when its immutable lock records a versioned release.
            expected_release = ({"Ubuntu-24.04": "24.04", "Ubuntu-26.04": "26.04"}.get(args.distribution)
                                if args.distribution != "Ubuntu" else system.get("release"))
            if (expected_release is None or system.get("distribution") != "ubuntu" or
                    expected_release not in ("24.04", "26.04") or
                    system.get("release") != expected_release or system.get("architecture") != "amd64"):
                raise ValueError("host distribution must match the pinned v4-v6 system runtime identity")
            if lock["schema"] in (LOCK_SCHEMA_V5, LOCK_SCHEMA_V6):
                expected_fields = {"lockSha256", "lockPath", "manifestSha256", "manifestPath", "receiptSha256",
                    "receiptPath", "treeSha256", "distribution", "release", "architecture",
                    "sourceEvidenceSha256", "sourceEvidencePath", "sourceSnapshotSha256",
                    "repositorySignerFingerprint"}
                if lock["schema"] == LOCK_SCHEMA_V6:
                    expected_fields |= {"packageFileInventoryPath", "packageFileInventorySha256"}
                if (set(system) != expected_fields or system.get("sourceEvidencePath") !=
                        "provenance/system-runtime/source-evidence.tar.gz" or
                        system.get("repositorySignerFingerprint") != "F6ECB3762474EDA9D21B7022871920D1991BC93C" or
                        not SHA.fullmatch(system.get("sourceEvidenceSha256", "")) or
                        not SHA.fullmatch(system.get("sourceSnapshotSha256", ""))):
                    raise ValueError("host generator-route v5/v6 source provenance is malformed")
        required = ("usr/bin/python3", "core/CircuitWeave.Cli.dll",
                    "core/tools/linux/run-csharp-hls-generator-route.py",
                    "core/tools/linux/run-csharp-hls-generator-observe.py", "capture/dotnet/dotnet",
                    "usr/bin/bwrap", "usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2",
                    "usr/bin/dash", "usr/bin/cw-cgroup-dir")
        rows_by_path = {row["path"]: row for row in lock["files"]}
        for relative in required:
            if relative not in rows_by_path:
                raise ValueError(f"installed route lock omits Studio-required entrypoint: {relative}")
        if not (runtime / "usr/lib/x86_64-linux-gnu").is_dir():
            raise ValueError("installed route runtime is missing the Studio shell library directory")
        for relative in ("usr/bin/python3", "capture/dotnet/dotnet", "usr/bin/bwrap",
                         "usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2", "usr/bin/dash", "usr/bin/cw-cgroup-dir"):
            if not rows_by_path[relative]["executable"]:
                raise ValueError(f"installed route lock does not mark Studio-invoked binary executable: {relative}")
        host_pins = absolute_file(args.host_pins, "host-pins file")
        _, host_pins_sha = _read_host_pins(host_pins, runtime)
        trusted_key = absolute_file(args.trusted_public_key, "trusted public-key file")
        if not args.signing_key_id.strip() or len(args.signing_key_id) > 128:
            raise ValueError("signing key ID is empty or exceeds 128 characters")
        wsl_paths = (args.cgroup_root_wsl, args.work_root_wsl, args.budget_directory_wsl, args.signing_key_wsl)
        if any(not path.startswith("/") or "\\" in path or "\x00" in path or ".." in path.split("/") for path in wsl_paths):
            raise ValueError("WSL host paths must be normalized absolute paths")
        profile = {
            "schema": PROFILE_SCHEMA_V2 if lock["schema"] in (LOCK_SCHEMA_V2, LOCK_SCHEMA_V3, LOCK_SCHEMA_V4, LOCK_SCHEMA_V5, LOCK_SCHEMA_V6) else PROFILE_SCHEMA_V1,
            "distribution": args.distribution,
            "runtimeDirectory": str(runtime), "runtimeLockFilePath": str(lock_path),
            "runtimeLockSha256": lock_sha, "runtimeSourceSnapshotSha256": lock["sourceSnapshotSha256"],
            "hostPinsPath": str(host_pins), "hostPinsSha256": host_pins_sha,
            "trustedPublicKeyPath": str(trusted_key), "trustedPublicKeySha256": digest(trusted_key),
            "signingKeyId": args.signing_key_id,
            "cgroupRootWsl": args.cgroup_root_wsl, "workRootWsl": args.work_root_wsl,
            "budgetDirectoryWsl": args.budget_directory_wsl, "signingKeyWsl": args.signing_key_wsl,
        }
        if lock["schema"] in (LOCK_SCHEMA_V2, LOCK_SCHEMA_V3, LOCK_SCHEMA_V4, LOCK_SCHEMA_V5, LOCK_SCHEMA_V6):
            profile["sourceHead"] = lock["sourceHead"]
            profile["producerImageSha256"] = lock["producerImageSha256"]
        output = args.output
        if not output.is_absolute():
            raise ValueError("output profile path must be absolute")
        if output.exists() or output.is_symlink():
            raise ValueError("output profile already exists; refusing replacement")
        if not output.parent.is_dir():
            raise ValueError("output profile parent directory must already exist")
        data = (json.dumps(profile, ensure_ascii=False, separators=(",", ":")) + "\n").encode("utf-8")
        fd, stage = tempfile.mkstemp(prefix=output.name + ".", suffix=".tmp", dir=output.parent)
        try:
            with os.fdopen(fd, "wb") as stream:
                stream.write(data)
                stream.flush()
                os.fsync(stream.fileno())
            os.link(stage, output)
        finally:
            os.unlink(stage)
        print(json.dumps({"status": "Generated", "profilePath": str(output),
                          "runtimeLockSha256": lock_sha,
                          "runtimeSourceSnapshotSha256": lock["sourceSnapshotSha256"],
                          "hostPinsSha256": profile["hostPinsSha256"],
                          "trustedPublicKeySha256": profile["trustedPublicKeySha256"]}, separators=(",", ":")))
        return 0
    except (OSError, ValueError, TypeError, KeyError, json.JSONDecodeError) as error:
        print(json.dumps({"status": "Refused", "code": "CWHLS4005", "message": str(error)},
                         separators=(",", ":")), file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
