#!/usr/bin/env python3
"""Generate the Studio route-profile fragment from a pinned installed bundle and host inputs."""

import argparse
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import re
import sys
import tempfile

LOCK_SCHEMA_V1 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v1"
LOCK_SCHEMA_V2 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v2"
PROFILE_SCHEMA_V1 = "circuitweave.studio.csharp-hls-generator-route-profile/v1"
PROFILE_SCHEMA_V2 = "circuitweave.studio.csharp-hls-generator-route-profile/v2"
SHA = re.compile(r"\A[0-9a-fA-F]{64}\Z")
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


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--runtime-dir", required=True, type=Path)
    parser.add_argument("--lock-file", required=True, type=Path)
    parser.add_argument("--lock-sha256", required=True, help="external pin for exact installed lock bytes")
    parser.add_argument("--host-pins", required=True)
    parser.add_argument("--trusted-public-key", required=True)
    parser.add_argument("--signing-key-id", required=True)
    parser.add_argument("--distribution", choices=("Ubuntu", "Ubuntu-24.04"), required=True)
    parser.add_argument("--cgroup-root-wsl", required=True)
    parser.add_argument("--work-root-wsl", required=True)
    parser.add_argument("--budget-directory-wsl", required=True)
    parser.add_argument("--signing-key-wsl", required=True)
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    try:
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
        if (not isinstance(lock, dict) or lock.get("schema") not in (LOCK_SCHEMA_V1, LOCK_SCHEMA_V2) or
                lock.get("runtime") != "csharp-hls-generator-route-runtime" or lock.get("rid") != "linux-x64" or
                (lock.get("schema") == LOCK_SCHEMA_V1 and
                 set(lock) != {"schema", "runtime", "rid", "sourceSnapshotSha256", "fileCount", "totalBytes", "files"}) or
                (lock.get("schema") == LOCK_SCHEMA_V2 and
                 set(lock) != {"schema", "runtime", "rid", "sourceHead", "sourceSnapshotSha256",
                               "producerImageSha256", "components", "fileCount", "totalBytes", "files"}) or
                not isinstance(lock.get("sourceSnapshotSha256"), str) or
                not SHA.fullmatch(lock["sourceSnapshotSha256"])):
            raise ValueError("route runtime lock is not the exact supported v1 contract")
        if verified_lock != lock:
            raise ValueError("route runtime lock changed during validation")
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
        trusted_key = absolute_file(args.trusted_public_key, "trusted public-key file")
        if not args.signing_key_id.strip() or len(args.signing_key_id) > 128:
            raise ValueError("signing key ID is empty or exceeds 128 characters")
        wsl_paths = (args.cgroup_root_wsl, args.work_root_wsl, args.budget_directory_wsl, args.signing_key_wsl)
        if any(not path.startswith("/") or "\\" in path or "\x00" in path or ".." in path.split("/") for path in wsl_paths):
            raise ValueError("WSL host paths must be normalized absolute paths")
        profile = {
            "schema": PROFILE_SCHEMA_V2 if lock["schema"] == LOCK_SCHEMA_V2 else PROFILE_SCHEMA_V1,
            "distribution": args.distribution,
            "runtimeDirectory": str(runtime), "runtimeLockFilePath": str(lock_path),
            "runtimeLockSha256": lock_sha, "runtimeSourceSnapshotSha256": lock["sourceSnapshotSha256"],
            "hostPinsPath": str(host_pins), "hostPinsSha256": digest(host_pins),
            "trustedPublicKeyPath": str(trusted_key), "trustedPublicKeySha256": digest(trusted_key),
            "signingKeyId": args.signing_key_id,
            "cgroupRootWsl": args.cgroup_root_wsl, "workRootWsl": args.work_root_wsl,
            "budgetDirectoryWsl": args.budget_directory_wsl, "signingKeyWsl": args.signing_key_wsl,
        }
        if lock["schema"] == LOCK_SCHEMA_V2:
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
