#!/usr/bin/env python3
"""Verify and install an already composed C# HLS generator-route runtime bundle."""

import argparse
import base64
import ctypes
import errno
import hashlib
import importlib.util
import json
import ntpath
import os
from pathlib import Path, PurePosixPath
import re
import stat
import subprocess
import sys
import tempfile

SCHEMA_V1 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v1"
SCHEMA_V2 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v2"
SCHEMA_V3 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v3"
SCHEMA_V4 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v4"
SCHEMA_V5 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v5"
SCHEMA_V6 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v6"
SCHEMA_V7 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v7"
SCHEMA_V8 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v8"
SCHEMA_V9 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v9"
PATH_ENCODING_V1 = "percent-utf8-upper-hex-v1"
LOCK_NAME = "csharp-hls-generator-route-runtime-lock.json"
SYSTEM_LOCK_PATH = "provenance/system-runtime/system-lock.json"
SYSTEM_MANIFEST_PATH = "provenance/system-runtime/inputs.v1.json"
SYSTEM_RECEIPT_PATH = "provenance/system-runtime/acquisition-receipt.json"
SYSTEM_SOURCE_EVIDENCE_PATH = "provenance/system-runtime/source-evidence.tar.gz"
SYSTEM_PACKAGE_FILE_INVENTORY_PATH = "provenance/system-runtime/package-file-inventory.v1.json"
SYSTEM_PACKAGE_FILE_INVENTORY_SCHEMA = "circuitweave.csharp-hls-route-system-runtime-file-inventory/v1"
CGROUP_HELPER_LOCK_PATH = "provenance/cw-cgroup-dir/csharp-hls-cgroup-helper-runtime-lock.v1.json"
CGROUP_HELPER_RECEIPT_PATH = "provenance/cw-cgroup-dir/build-receipt.v1.json"
CGROUP_HELPER_BINARY_PATH = "usr/bin/cw-cgroup-dir"
CGROUP_HELPER_SOURCE_PATH = "provenance/cw-cgroup-dir/source.c"
CGROUP_HELPER_LICENSE_PATH = "provenance/cw-cgroup-dir/LICENSE"
CGROUP_HELPER_LOCK_SCHEMA = "circuitweave.csharp-hls-route-cgroup-helper-runtime-lock/v1"
CGROUP_HELPER_RECEIPT_SCHEMA = "circuitweave.csharp-hls-route-cgroup-helper-build-receipt/v1"
CGROUP_HELPER_SOURCE_PATH_IN_REPO = "samples/HybridCPU/wsl-cgroup-dir.c"
CGROUP_HELPER_LICENSE_PATH_IN_REPO = "LICENSE"
MAX_FILES = 10_000
MAX_FILES_V7 = 30_000
MAX_FILE_BYTES = 512 * 1024 * 1024
MAX_TOTAL_BYTES = 8 * 1024 * 1024 * 1024
MAX_LOCK_BYTES = 8 * 1024 * 1024
SHA = re.compile(r"\A[0-9a-fA-F]{64}\Z")
RELATIVE = re.compile(r"\A[A-Za-z0-9._+-]+(?:/[A-Za-z0-9._+-]+)*\Z")
ENCODED_RELATIVE = re.compile(r"\A(?:[A-Za-z0-9._+-]|%[0-9A-F]{2})+(?:/(?:[A-Za-z0-9._+-]|%[0-9A-F]{2})+)*\Z")
MAX_OMITTED_MAN_SYMLINKS = 4096
SYSTEM_ACQUISITION_V1 = "circuitweave.csharp-hls-route-system-runtime-acquisition/v1"
SYSTEM_ACQUISITION_V2 = "circuitweave.csharp-hls-route-system-runtime-acquisition/v2"
SYSTEM_ACQUISITION_V3 = "circuitweave.csharp-hls-route-system-runtime-acquisition/v3"
SYSTEM_ACQUISITION_V4 = "circuitweave.csharp-hls-route-system-runtime-acquisition/v4"
SYSTEM_ACQUISITION_V5 = "circuitweave.csharp-hls-route-system-runtime-acquisition/v5"
SYSTEM_ACQUISITION_V6 = "circuitweave.csharp-hls-route-system-runtime-acquisition/v6"
SYSTEM_ACQUISITION_V7 = "circuitweave.csharp-hls-route-system-runtime-acquisition/v7"
SYSTEM_ACQUISITION_V8 = "circuitweave.csharp-hls-route-system-runtime-acquisition/v8"
SYSTEM_ACQUISITION_V9 = "circuitweave.csharp-hls-route-system-runtime-acquisition/v9"
SYSTEM_SIGNER_FINGERPRINT = "F6ECB3762474EDA9D21B7022871920D1991BC93C"
SYSTEMD_MASK_ALIASES = frozenset({
    "etc/systemd/system-generators/systemd-gpt-auto-generator",
    "usr/lib/systemd/system/cryptdisks-early.service",
    "usr/lib/systemd/system/cryptdisks.service",
    "usr/lib/systemd/system/hwclock.service",
    "usr/lib/systemd/system/x11-common.service",
})
_PUBLISHER_PATH = Path(__file__).with_name("publish-csharp-hls-generator-route-runtime.py")
_PUBLISHER_SPEC = importlib.util.spec_from_file_location("cwhls_route_publisher_for_installer", _PUBLISHER_PATH)
_PUBLISHER = importlib.util.module_from_spec(_PUBLISHER_SPEC)
_PUBLISHER_SPEC.loader.exec_module(_PUBLISHER)


def locked_path(relative: str, encoded: bool) -> str:
    if not encoded:
        if not isinstance(relative, str) or not RELATIVE.fullmatch(relative):
            raise ValueError("runtime path is not a canonical portable relative path")
        return relative
    if not isinstance(relative, str) or not ENCODED_RELATIVE.fullmatch(relative):
        raise ValueError("runtime path is not a canonical percent-encoded relative path")
    raw = _PUBLISHER.decode_portable_posix_path(relative)
    if _PUBLISHER.encode_portable_posix_path(raw) != relative:
        raise ValueError("runtime path percent encoding is not canonical")
    return raw


def digest(path: Path) -> str:
    value = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            value.update(chunk)
    return value.hexdigest()


def canonical_json_bytes(value) -> bytes:
    return (json.dumps(value, ensure_ascii=False, sort_keys=True, separators=(",", ":")) + "\n").encode("utf-8")


def verify_cgroup_helper_component(runtime: Path, component: dict, rows: list[dict], encoded_paths: bool) -> None:
    component_fields = {"lockSha256", "lockPath", "sourceCommit", "sourceSnapshotSha256", "sourceSha256",
        "licenseSha256", "buildReceiptSha256", "toolchainIdentitySha256", "binaryPath", "binarySha256",
        "binaryBytes", "fileCount", "totalBytes"}
    if not isinstance(component, dict) or set(component) != component_fields:
        raise ValueError("generator-route v9 cgroup-helper component fields are malformed")
    digest_fields = ("lockSha256", "sourceSnapshotSha256", "sourceSha256", "licenseSha256",
                     "buildReceiptSha256", "toolchainIdentitySha256", "binarySha256")
    for field in digest_fields:
        if not isinstance(component.get(field), str) or not re.fullmatch(r"[0-9a-f]{64}", component[field]):
            raise ValueError("generator-route v9 cgroup-helper digest is malformed: " + field)
    if (component["lockPath"] != CGROUP_HELPER_LOCK_PATH or
            not isinstance(component["sourceCommit"], str) or not re.fullmatch(r"[0-9a-f]{40}", component["sourceCommit"]) or
            component["binaryPath"] != CGROUP_HELPER_BINARY_PATH or
            type(component["binaryBytes"]) is not int or not 1 <= component["binaryBytes"] <= MAX_FILE_BYTES or
            type(component["fileCount"]) is not int or component["fileCount"] != 4 or
            type(component["totalBytes"]) is not int or not 1 <= component["totalBytes"] <= 12 * 1024 * 1024):
        raise ValueError("generator-route v9 cgroup-helper identity differs from the reviewed source/build pin")

    rows_by_raw_path = {}
    for row in rows:
        raw_path = locked_path(row["path"], encoded_paths)
        rows_by_raw_path[raw_path] = row
    lock_row = rows_by_raw_path.get(CGROUP_HELPER_LOCK_PATH)
    if lock_row is None or lock_row["sha256"].lower() != component["lockSha256"]:
        raise ValueError("generator-route v9 cgroup-helper lock row does not match its component pin")
    lock_path = runtime / CGROUP_HELPER_LOCK_PATH
    try:
        lock_bytes = lock_path.read_bytes()
        helper_lock = json.loads(lock_bytes, object_pairs_hook=unique_object)
    except (OSError, UnicodeDecodeError, json.JSONDecodeError) as error:
        raise ValueError("generator-route v9 cgroup-helper lock artifact is unavailable or malformed") from error
    if digest(lock_path) != component["lockSha256"] or not isinstance(helper_lock, dict):
        raise ValueError("generator-route v9 cgroup-helper lock bytes do not match their SHA pin")
    helper_lock_fields = {"schema", "component", "sourceRepository", "sourceCommit", "sourcePath", "sourceSha256",
        "sourceSnapshotSha256", "licensePath", "licenseSha256", "buildReceiptPath", "buildReceiptSha256",
        "toolchainIdentitySha256", "binaryPath", "binaryBytes", "binarySha256", "fileCount", "totalBytes", "files"}
    if set(helper_lock) != helper_lock_fields or helper_lock.get("schema") != CGROUP_HELPER_LOCK_SCHEMA:
        raise ValueError("generator-route v9 cgroup-helper source-build lock schema is unsupported")
    if (helper_lock.get("component") != "cw-cgroup-dir" or
            helper_lock.get("sourceRepository") != "CircuitWeave-Studio" or
            helper_lock.get("sourceCommit") != component["sourceCommit"] or
            not isinstance(helper_lock.get("sourcePath"), str) or
            helper_lock.get("sourceSha256") != component["sourceSha256"] or
            helper_lock.get("sourceSnapshotSha256") != component["sourceSnapshotSha256"] or
            not isinstance(helper_lock.get("licensePath"), str) or
            helper_lock.get("licenseSha256") != component["licenseSha256"] or
            helper_lock.get("buildReceiptPath") != CGROUP_HELPER_RECEIPT_PATH or
            helper_lock.get("buildReceiptSha256") != component["buildReceiptSha256"] or
            helper_lock.get("toolchainIdentitySha256") != component["toolchainIdentitySha256"] or
            helper_lock.get("binaryPath") != CGROUP_HELPER_BINARY_PATH or
            helper_lock.get("binaryBytes") != component["binaryBytes"] or
            helper_lock.get("binarySha256") != component["binarySha256"] or
            helper_lock.get("fileCount") != component["fileCount"] or
            type(helper_lock.get("totalBytes")) is not int or helper_lock["totalBytes"] != component["totalBytes"]):
        raise ValueError("generator-route v9 cgroup-helper source/build lock disagrees with its component pin")

    expected_paths = sorted([CGROUP_HELPER_LICENSE_PATH, CGROUP_HELPER_RECEIPT_PATH,
        CGROUP_HELPER_SOURCE_PATH, CGROUP_HELPER_BINARY_PATH], key=lambda value: value.encode("utf-8"))
    helper_files = helper_lock.get("files")
    if not isinstance(helper_files, list) or len(helper_files) != 4:
        raise ValueError("generator-route v9 cgroup-helper locked file inventory is malformed")
    helper_rows = {}
    helper_total = 0
    for expected_path, helper_row in zip(expected_paths, helper_files):
        if (not isinstance(helper_row, dict) or set(helper_row) != {"path", "bytes", "sha256"} or
                helper_row.get("path") != expected_path or type(helper_row.get("bytes")) is not int or
                not 1 <= helper_row["bytes"] <= 8 * 1024 * 1024 or
                not isinstance(helper_row.get("sha256"), str) or not re.fullmatch(r"[0-9a-f]{64}", helper_row["sha256"])):
            raise ValueError("generator-route v9 cgroup-helper file inventory row is malformed")
        helper_rows[expected_path] = helper_row
        helper_total += helper_row["bytes"]
        route_path = _PUBLISHER.encode_portable_posix_path(expected_path) if encoded_paths else expected_path
        route_row = next((row for row in rows if row["path"] == route_path), None)
        path = runtime / expected_path
        if (route_row is None or route_row["bytes"] != helper_row["bytes"] or
                route_row["sha256"].lower() != helper_row["sha256"] or
                not path.is_file() or path.is_symlink() or path.stat().st_size != helper_row["bytes"] or
                digest(path) != helper_row["sha256"]):
            raise ValueError("generator-route v9 cgroup-helper installed file does not match its source-build lock: " + expected_path)
    if helper_total != component["totalBytes"] or helper_lock.get("fileCount") != len(helper_files):
        raise ValueError("generator-route v9 cgroup-helper inventory counters are inconsistent")
    if (helper_rows[CGROUP_HELPER_SOURCE_PATH]["sha256"] != component["sourceSha256"] or
            helper_rows[CGROUP_HELPER_LICENSE_PATH]["sha256"] != component["licenseSha256"] or
            helper_rows[CGROUP_HELPER_RECEIPT_PATH]["sha256"] != component["buildReceiptSha256"] or
            helper_rows[CGROUP_HELPER_BINARY_PATH]["sha256"] != component["binarySha256"] or
            helper_rows[CGROUP_HELPER_BINARY_PATH]["bytes"] != component["binaryBytes"]):
        raise ValueError("generator-route v9 cgroup-helper file hashes disagree with their component pins")

    source_bytes = (runtime / CGROUP_HELPER_SOURCE_PATH).read_bytes()
    license_bytes = (runtime / CGROUP_HELPER_LICENSE_PATH).read_bytes()
    source_snapshot_rows = sorted([
        (helper_lock["sourcePath"], len(source_bytes), digest(runtime / CGROUP_HELPER_SOURCE_PATH)),
        (helper_lock["licensePath"], len(license_bytes), digest(runtime / CGROUP_HELPER_LICENSE_PATH)),
    ], key=lambda row: row[0].encode("utf-8"))
    source_snapshot = b"circuitweave.csharp-hls-route-cgroup-helper-source-snapshot/v1\n" + b"".join(
        f"{path}\t{size}\t{file_sha}\n".encode("utf-8") for path, size, file_sha in source_snapshot_rows)
    if hashlib.sha256(source_snapshot).hexdigest() != component["sourceSnapshotSha256"]:
        raise ValueError("generator-route v9 cgroup-helper source snapshot identity is inconsistent")

    receipt_path = runtime / CGROUP_HELPER_RECEIPT_PATH
    try:
        receipt_bytes = receipt_path.read_bytes()
        receipt = json.loads(receipt_bytes, object_pairs_hook=unique_object)
    except (OSError, UnicodeDecodeError, json.JSONDecodeError) as error:
        raise ValueError("generator-route v9 cgroup-helper build receipt is unavailable or malformed") from error
    receipt_fields = {"schema", "sourceRepository", "sourceCommit", "sourcePath", "sourceSha256",
        "sourceSnapshotSha256", "licensePath", "licenseSha256", "target", "toolchain", "toolchainIdentitySha256",
        "buildArguments", "buildCommand", "environment", "reproducibility", "binaryPath", "binaryBytes",
        "binarySha256", "binaryBuildIdSha1"}
    if set(receipt) != receipt_fields or receipt.get("schema") != CGROUP_HELPER_RECEIPT_SCHEMA:
        raise ValueError("generator-route v9 cgroup-helper build receipt schema is unsupported")
    toolchain = receipt.get("toolchain")
    if (receipt.get("sourceRepository") != helper_lock["sourceRepository"] or
            receipt.get("sourceCommit") != component["sourceCommit"] or
            receipt.get("sourcePath") != helper_lock["sourcePath"] or
            receipt.get("sourceSha256") != component["sourceSha256"] or
            receipt.get("sourceSnapshotSha256") != component["sourceSnapshotSha256"] or
            receipt.get("licensePath") != helper_lock["licensePath"] or
            receipt.get("licenseSha256") != component["licenseSha256"] or
            receipt.get("target") != {"distribution": "Ubuntu", "release": "24.04", "architecture": "x86_64"} or
            not isinstance(toolchain, dict) or receipt.get("toolchainIdentitySha256") != component["toolchainIdentitySha256"] or
            hashlib.sha256(canonical_json_bytes(toolchain)).hexdigest() != component["toolchainIdentitySha256"] or
            receipt.get("buildArguments") != ["-static-pie", "-O2"] or
            receipt.get("buildCommand") != ["/usr/bin/gcc-13", "-static-pie", "-O2", "-o",
                "<output>/usr/bin/cw-cgroup-dir", "<source>/wsl-cgroup-dir.c"] or
            receipt.get("environment") != {"PATH": "/usr/bin:/bin", "LC_ALL": "C", "LANG": "C"} or
            receipt.get("reproducibility") != "two-clean-builds-byte-identical" or
            receipt.get("binaryPath") != CGROUP_HELPER_BINARY_PATH or
            receipt.get("binaryBytes") != component["binaryBytes"] or
            receipt.get("binarySha256") != component["binarySha256"] or
            not isinstance(receipt.get("binaryBuildIdSha1"), str) or
            digest(receipt_path) != component["buildReceiptSha256"]):
        raise ValueError("generator-route v9 cgroup-helper build receipt disagrees with its source/build pins")
    if (toolchain.get("schema") != "circuitweave.csharp-hls-route-cgroup-helper-toolchain/v1" or
            toolchain.get("distribution") != "Ubuntu 24.04" or toolchain.get("architecture") != "x86_64" or
            toolchain.get("compiler") != "gcc-13" or toolchain.get("compilerVersion") != "13.3.0" or
            not isinstance(toolchain.get("packages"), dict) or
            set(toolchain["packages"]) != {"gcc-13", "cpp-13", "binutils", "libc6-dev"} or
            not isinstance(toolchain.get("files"), list) or not toolchain["files"] or
            toolchain.get("environment") != {"PATH": "/usr/bin:/bin", "LC_ALL": "C", "LANG": "C"}):
        raise ValueError("generator-route v9 cgroup-helper toolchain evidence is malformed")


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
            if error in {errno.EINVAL, errno.ENOSYS, getattr(errno, "EOPNOTSUPP", errno.EINVAL)}:
                # DrvFs does not implement renameat2(RENAME_NOREPLACE). On a WSL-mounted
                # Windows drive, use Windows' atomic no-replace directory move instead.
                windows_noreplace_move(source, destination)
                return
            raise OSError(error, os.strerror(error), str(destination))
        return
    if os.name == "nt":
        # MoveFile semantics used by os.rename fail if any destination already exists.
        os.rename(source, destination)
        return
    raise RuntimeError("atomic no-replace publication is supported only on Linux and Windows")


def find_windows_powershell(windows_drive: str) -> str:
    windows_root = os.environ.get("WINDIR") or os.environ.get("windir")
    if not windows_root:
        windows_root = windows_drive + "\\Windows"
    candidate = ntpath.join(windows_root, "System32", "WindowsPowerShell", "v1.0", "powershell.exe")
    try:
        result = subprocess.run(["wslpath", "-u", candidate], check=True,
                                stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                                text=True, timeout=15,
                                env={"PATH": "/usr/bin:/bin", "LC_ALL": "C", "LANG": "C"})
    except (OSError, subprocess.SubprocessError) as error:
        raise RuntimeError("cannot locate Windows PowerShell for the no-replace move") from error
    linux_candidate = Path(result.stdout.rstrip("\r\n"))
    if not linux_candidate.is_absolute() or not linux_candidate.is_file():
        raise RuntimeError("powershell.exe was not found on the Windows system volume")
    if not os.access(linux_candidate, os.X_OK):
        raise RuntimeError("powershell.exe exists but WSL cannot execute it; enable Windows interop and executable access")
    return str(linux_candidate)


def windows_noreplace_move(source: Path, destination: Path):
    """Publish a same-volume WSL path through Windows Directory.Move semantics.

    The PowerShell command is UTF-16LE/base64 encoded and path arguments are
    escaped as PowerShell single-quoted literals. Directory.Move fails if the
    destination exists, so publication remains atomic and no-replace on NTFS.
    """
    def windows_path(path: Path) -> str:
        try:
            result = subprocess.run(["wslpath", "-w", str(path)], check=True,
                                    stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                                    text=True, timeout=15,
                                    env={"PATH": "/usr/bin:/bin", "LC_ALL": "C", "LANG": "C"})
        except (OSError, subprocess.SubprocessError) as error:
            raise RuntimeError("cannot convert install paths for the Windows no-replace move") from error
        value = result.stdout.rstrip("\r\n")
        if not value or "\n" in value or "\r" in value:
            raise RuntimeError("wslpath returned a malformed Windows install path")
        drive, tail = ntpath.splitdrive(value)
        if len(drive) != 2 or drive[1] != ":" or not tail.startswith("\\"):
            raise RuntimeError("Windows no-replace fallback requires a local mounted drive path")
        return value

    source_windows = windows_path(source)
    destination_windows = windows_path(destination)
    source_drive, _ = ntpath.splitdrive(source_windows)
    destination_drive, _ = ntpath.splitdrive(destination_windows)
    if source_drive.casefold() != destination_drive.casefold():
        raise RuntimeError("Windows no-replace fallback requires source and destination on the same drive")

    def ps_literal(value: str) -> str:
        return "'" + value.replace("'", "''") + "'"

    script = ("$ErrorActionPreference = 'Stop'; "
              f"[System.IO.Directory]::Move({ps_literal(source_windows)}, "
              f"{ps_literal(destination_windows)})")
    encoded = base64.b64encode(script.encode("utf-16le")).decode("ascii")
    executable = find_windows_powershell(source_drive)
    try:
        subprocess.run([executable, "-NoLogo", "-NoProfile", "-NonInteractive",
                        "-EncodedCommand", encoded], check=True,
                       stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=60)
    except subprocess.CalledProcessError as error:
        raise OSError(errno.EIO, "Windows Directory.Move refused route installation", str(destination)) from error
    except (OSError, subprocess.SubprocessError) as error:
        raise RuntimeError("Windows atomic no-replace route publication failed") from error


def normalized_link_target(link_path: str, target: str) -> str:
    if (not isinstance(target, str) or not target or "\x00" in target or
            (os.name == "nt" and "\\" in target)):
        raise ValueError("omitted symlink target is malformed")
    absolute = target.startswith("/")
    stack = [] if absolute else link_path.split("/")[:-1]
    for part in target.split("/"):
        if part in ("", "."):
            continue
        if part == "..":
            if not stack:
                raise ValueError("omitted symlink target escapes package root")
            stack.pop()
        else:
            stack.append(part)
    if not stack:
        raise ValueError("omitted symlink targets package root")
    return "/".join(stack)


def verify_system_omissions(runtime: Path, receipt: dict, manifest: dict, rows_by_path: dict):
    if receipt["schema"] == SYSTEM_ACQUISITION_V1:
        return
    v9 = receipt["schema"] == SYSTEM_ACQUISITION_V9
    v3plus = receipt["schema"] in (SYSTEM_ACQUISITION_V3, SYSTEM_ACQUISITION_V4, SYSTEM_ACQUISITION_V5,
                                    SYSTEM_ACQUISITION_V6, SYSTEM_ACQUISITION_V7, SYSTEM_ACQUISITION_V8,
                                    SYSTEM_ACQUISITION_V9)
    v4 = receipt["schema"] in (SYSTEM_ACQUISITION_V4, SYSTEM_ACQUISITION_V5,
                                SYSTEM_ACQUISITION_V6, SYSTEM_ACQUISITION_V7, SYSTEM_ACQUISITION_V8,
                                SYSTEM_ACQUISITION_V9)
    v5 = receipt["schema"] in (SYSTEM_ACQUISITION_V5, SYSTEM_ACQUISITION_V6,
                                SYSTEM_ACQUISITION_V7, SYSTEM_ACQUISITION_V8, SYSTEM_ACQUISITION_V9)
    v6 = receipt["schema"] in (SYSTEM_ACQUISITION_V6, SYSTEM_ACQUISITION_V7, SYSTEM_ACQUISITION_V8,
                                SYSTEM_ACQUISITION_V9)
    v7 = receipt["schema"] in (SYSTEM_ACQUISITION_V7, SYSTEM_ACQUISITION_V8, SYSTEM_ACQUISITION_V9)
    v8 = receipt["schema"] in (SYSTEM_ACQUISITION_V8, SYSTEM_ACQUISITION_V9)
    omissions = receipt.get("omittedSymlinks" if v3plus else "omittedDanglingManSymlinks")
    count = receipt.get("omittedSymlinkCount" if v3plus else "omittedDanglingManSymlinkCount")
    if (not isinstance(omissions, list) or not (0 if v9 else 1) <= len(omissions) <= MAX_OMITTED_MAN_SYMLINKS or
            not isinstance(count, int) or isinstance(count, bool) or count != len(omissions)):
        raise ValueError("generator-route v4 omitted manpage links/count are malformed")
    if v8 and sum(1 for omission in omissions if isinstance(omission, dict) and
                  omission.get("reason") == "locale-catalog-alias") > 64:
        raise ValueError("locale catalog omission count exceeds its bound")
    pinned = {(p.get("name"), p.get("version"), p.get("architecture"), p.get("fileName"), p.get("sha256"))
              for p in manifest["packages"] if isinstance(p, dict)}
    omitted_paths = set()
    normalized = {}
    reasons = {}
    previous = ""
    package_fields = {"name", "version", "architecture", "fileName", "archiveSha256"}
    for item in omissions:
        omission_fields = {"path", "target", "package", "reason"} if v3plus else {"path", "target", "package"}
        if (not isinstance(item, dict) or set(item) != omission_fields or
                not isinstance(item.get("path"), str) or
                not RELATIVE.fullmatch(item["path"]) or not isinstance(item.get("target"), str) or
                len(item["target"]) > 4096 or not isinstance(item.get("package"), dict) or
                set(item["package"]) != package_fields):
            raise ValueError("generator-route v4 omitted symlink is malformed")
        path = item["path"]
        reason = item.get("reason", "dangling-target")
        if ((reason == "dangling-target" and not path.startswith("usr/share/man/")) or
                (reason == "directory-alias" and not path.startswith("usr/share/doc/")) or
                (reason == "unowned-system-config-alias" and
                 (not ((v4 and path == "etc/modules-load.d/modules.conf" and
                        item["target"] == "../modules") or
                       (v7 and path == "usr/lib/environment.d/99-environment.conf" and
                        item["target"] == "/etc/environment")) or
                  item["package"].get("name") != "systemd")) or
                (reason == "masked-device-alias" and
                 (not v5 or path not in SYSTEMD_MASK_ALIASES or
                  item["target"] != "/dev/null" or item["package"].get("name") != "systemd")) or
                (reason == "systemd-user-directory-alias" and
                 (not v6 or path != "etc/xdg/systemd/user" or item["target"] != "../../systemd/user" or
                  item["package"].get("name") != "systemd")) or
                (reason == "locale-catalog-alias" and
                 (not v8 or re.fullmatch(r"usr/share/locale/(?:[a-z]{2}|(?:pt_BR|zh_CN|zh_TW))/LC_TIME/coreutils\.mo",
                                          path) is None or
                  item["target"] != "../LC_MESSAGES/coreutils.mo" or item["package"].get("name") != "gnu-coreutils")) or
                reason not in ("dangling-target", "directory-alias", "unowned-system-config-alias",
                               "masked-device-alias", "systemd-user-directory-alias", "locale-catalog-alias") or
                (reason == "unowned-system-config-alias" and not v4) or
                (not v3plus and reason != "dangling-target") or
                (receipt["schema"] == SYSTEM_ACQUISITION_V3 and reason == "unowned-system-config-alias")):
            raise ValueError("generator-route v4 omitted symlink reason does not match its path scope")
        if path in omitted_paths or (previous and path <= previous):
            raise ValueError("generator-route v4 omitted manpage links are duplicated or unsorted")
        omitted_paths.add(path)
        previous = path
        pkg = item["package"]
        if (pkg["name"], pkg["version"], pkg["architecture"], pkg["fileName"], pkg["archiveSha256"]) not in pinned:
            raise ValueError("generator-route v4 omitted link package does not match manifest")
        if reason == "masked-device-alias":
            reasons[path] = reason
            continue
        try:
            target = normalized_link_target(path, item["target"])
            if not RELATIVE.fullmatch(target):
                raise ValueError("omitted target is not portable")
            if reason == "locale-catalog-alias":
                expected_target = path.rsplit("/", 2)[0] + "/LC_MESSAGES/coreutils.mo"
                if target != expected_target:
                    raise ValueError("locale catalog omission target is not the exact locale sibling")
            normalized[path] = target
            reasons[path] = reason
        except ValueError as error:
            raise ValueError("generator-route v4 omitted link target is unsafe") from error
    def terminal_target(start: str) -> str:
        visited = set()
        current = start
        while current in normalized:
            if current in visited:
                raise ValueError("generator-route v4 omitted links contain a loop")
            visited.add(current)
            current = normalized[current]
        return current

    for path in normalized:
        if path in rows_by_path:
            raise ValueError("generator-route v4 omitted link path is present in runtime inventory")
        candidate_path = runtime.joinpath(*path.split("/"))
        if candidate_path.exists() or candidate_path.is_symlink():
            raise ValueError("generator-route v4 omitted link path exists on disk")
        terminal = terminal_target(path)
        if reasons[path] == "masked-device-alias":
            continue
        if terminal in rows_by_path:
            raise ValueError("generator-route v4 omitted link resolves to a present file")
        candidate_target = runtime.joinpath(*terminal.split("/"))
        if reasons[path] == "systemd-user-directory-alias":
            if terminal != "etc/systemd/user":
                raise ValueError("generator-route v6 systemd user alias target is outside its exact package path")
            # The acquired system tree proves this exact target is a directory. It
            # may be empty and therefore absent from the file-only route inventory.
            if candidate_target.exists() and (not candidate_target.is_dir() or candidate_target.is_symlink()):
                raise ValueError("generator-route v6 systemd user alias target is not a directory")
        elif reasons[path] == "directory-alias":
            # The acquisition receipt binds the validated package tree. A directory
            # that was empty in that tree may be absent from this file-only route.
            if candidate_target.exists() and (not candidate_target.is_dir() or candidate_target.is_symlink()):
                raise ValueError("generator-route v4 directory alias target is not a directory")
        elif candidate_target.exists() or candidate_target.is_symlink():
            raise ValueError("generator-route v4 dangling link resolves to a present target")


def unique_object(pairs):
    value = {}
    for key, item in pairs:
        if key in value:
            raise ValueError(f"duplicate JSON property: {key}")
        value[key] = item
    return value


def verify_v4_system_provenance(runtime: Path, system: dict, rows: list[dict], allow_v9: bool = False,
                               encoded_paths: bool = False):
    expected_paths = {"lockPath": SYSTEM_LOCK_PATH, "manifestPath": SYSTEM_MANIFEST_PATH,
                      "receiptPath": SYSTEM_RECEIPT_PATH}
    for key, expected in expected_paths.items():
        if system.get(key) != expected:
            raise ValueError("generator-route v4 system provenance path is not canonical")
    for key in ("lockSha256", "manifestSha256", "receiptSha256", "treeSha256"):
        if not isinstance(system.get(key), str) or not SHA.fullmatch(system[key]):
            raise ValueError("generator-route v4 system provenance digest is malformed")
    if (not isinstance(system.get("distribution"), str) or
            not re.fullmatch(r"[a-z][a-z0-9-]{1,31}", system["distribution"]) or
            not isinstance(system.get("release"), str) or
            not re.fullmatch(r"[0-9][A-Za-z0-9.~-]{0,31}", system["release"]) or
            not isinstance(system.get("architecture"), str) or
            not re.fullmatch(r"[a-z0-9][a-z0-9-]{0,31}", system["architecture"])):
        raise ValueError("generator-route v4 system distribution identity is malformed")
    rows_by_path = {row["path"]: row for row in rows}
    for path_field, digest_field in (("lockPath", "lockSha256"), ("manifestPath", "manifestSha256"),
                                    ("receiptPath", "receiptSha256")):
        row = rows_by_path.get(system[path_field])
        if not isinstance(row, dict) or row["sha256"] != system[digest_field]:
            raise ValueError("generator-route v4 provenance file is not bound by runtime inventory")
    artifact_bytes = {}
    for path_field, digest_field in (("lockPath", "lockSha256"), ("manifestPath", "manifestSha256"),
                                    ("receiptPath", "receiptSha256")):
        path = runtime.joinpath(*PurePosixPath(system[path_field]).parts)
        data = path.read_bytes()
        if len(data) != rows_by_path[system[path_field]]["bytes"] or hashlib.sha256(data).hexdigest() != system[digest_field]:
            raise ValueError("generator-route v4 provenance artifact bytes do not match component digest")
        artifact_bytes[path_field] = data
    system_lock = json.loads(artifact_bytes["lockPath"], object_pairs_hook=unique_object)
    manifest = json.loads(artifact_bytes["manifestPath"], object_pairs_hook=unique_object)
    receipt = json.loads(artifact_bytes["receiptPath"], object_pairs_hook=unique_object)
    if not isinstance(system_lock, list):
        raise ValueError("generator-route v4 system lock artifact is malformed")
    previous = ""
    for item in system_lock:
        if (not isinstance(item, dict) or set(item) != {"path", "length", "sha256"} or
                not isinstance(item.get("path"), str) or
                (encoded_paths and not ENCODED_RELATIVE.fullmatch(item["path"])) or
                (not encoded_paths and not RELATIVE.fullmatch(item["path"])) or
                (previous and item["path"] <= previous) or not isinstance(item.get("length"), int) or
                isinstance(item["length"], bool) or item["length"] < 0 or
                not isinstance(item.get("sha256"), str) or not SHA.fullmatch(item["sha256"])):
            raise ValueError("generator-route v4 system lock entry is malformed")
        if encoded_paths:
            locked_path(item["path"], True)
        previous = item["path"]
        route_row = rows_by_path.get(item["path"])
        if (not isinstance(route_row, dict) or route_row["bytes"] != item["length"] or
                route_row["sha256"] != item["sha256"].lower()):
            raise ValueError("generator-route v4 system lock entry disagrees with runtime inventory")
    receipt_base_fields = {"schema", "manifestSha256", "distribution", "release", "architecture",
                           "dpkgDebVersion", "treeSha256", "fileCount", "totalBytes", "packages"}
    receipt_schema = receipt.get("schema") if isinstance(receipt, dict) else None
    receipt_fields = (receipt_base_fields if receipt_schema == SYSTEM_ACQUISITION_V1 else
                      receipt_base_fields | {"omittedDanglingManSymlinkCount", "omittedDanglingManSymlinks"}
                      if receipt_schema == SYSTEM_ACQUISITION_V2 else
                      receipt_base_fields | {"omittedSymlinkCount", "omittedSymlinks"}
                      if receipt_schema in (SYSTEM_ACQUISITION_V3, SYSTEM_ACQUISITION_V4,
                                            SYSTEM_ACQUISITION_V5, SYSTEM_ACQUISITION_V6,
                                            SYSTEM_ACQUISITION_V7, SYSTEM_ACQUISITION_V8) else
                      receipt_base_fields | {"omittedSymlinkCount", "omittedSymlinks", "sourceEvidenceSha256",
                          "sourceSnapshotSha256", "repositorySignerFingerprint"}
                      if receipt_schema == SYSTEM_ACQUISITION_V9 and allow_v9 else None)
    if (not isinstance(manifest, dict) or set(manifest) != {"schema", "distribution", "release", "architecture", "packages"} or
            manifest.get("schema") != "circuitweave.csharp-hls-route-system-runtime-inputs/v1" or
            manifest.get("distribution") != system["distribution"] or manifest.get("release") != system["release"] or
            manifest.get("architecture") != system["architecture"] or not isinstance(manifest.get("packages"), list) or
            not isinstance(receipt, dict) or receipt_fields is None or set(receipt) != receipt_fields or
            receipt.get("manifestSha256") != system["manifestSha256"] or
            receipt.get("distribution") != system["distribution"] or receipt.get("release") != system["release"] or
            receipt.get("architecture") != system["architecture"] or receipt.get("treeSha256") != system["treeSha256"] or
            not isinstance(receipt.get("dpkgDebVersion"), str) or not receipt["dpkgDebVersion"] or
            not isinstance(receipt.get("fileCount"), int) or isinstance(receipt["fileCount"], bool) or
            receipt["fileCount"] < 1 or not isinstance(receipt.get("totalBytes"), int) or
            isinstance(receipt["totalBytes"], bool) or receipt["totalBytes"] < 1 or
            not isinstance(receipt.get("packages"), list) or len(receipt["packages"]) != len(manifest["packages"])):
        raise ValueError("generator-route v4 system manifest and receipt identities disagree")
    for pinned, observed in zip(manifest["packages"], receipt["packages"]):
        if (not isinstance(pinned, dict) or set(pinned) != {"name", "version", "architecture", "fileName", "url", "sha256"} or
                not isinstance(observed, dict) or set(observed) != {"name", "version", "architecture", "fileName",
                    "archiveSha256", "fileCount", "expandedBytes"} or
                not isinstance(observed.get("fileCount"), int) or isinstance(observed.get("fileCount"), bool) or
                observed["fileCount"] < 0 or not isinstance(observed.get("expandedBytes"), int) or
                isinstance(observed.get("expandedBytes"), bool) or observed["expandedBytes"] < 0 or
                any(observed.get(receipt_key) != pinned.get(manifest_key) for receipt_key, manifest_key in (
                    ("name", "name"), ("version", "version"), ("architecture", "architecture"),
                    ("fileName", "fileName"), ("archiveSha256", "sha256")))):
            raise ValueError("generator-route v4 package receipt does not match manifest")
    verify_system_omissions(runtime, receipt, manifest, rows_by_path)
    if (sum(row["fileCount"] for row in receipt["packages"]) != receipt["fileCount"] or
            sum(row["expandedBytes"] for row in receipt["packages"]) != receipt["totalBytes"]):
        raise ValueError("generator-route v4 package receipt counters are inconsistent")


def verify_v5_source_provenance(runtime: Path, system: dict, rows: list[dict], encoded_paths: bool = False):
    if (system.get("sourceEvidencePath") != SYSTEM_SOURCE_EVIDENCE_PATH or
            not isinstance(system.get("sourceEvidenceSha256"), str) or
            not SHA.fullmatch(system["sourceEvidenceSha256"]) or
            not isinstance(system.get("sourceSnapshotSha256"), str) or
            not SHA.fullmatch(system["sourceSnapshotSha256"]) or
            system.get("repositorySignerFingerprint") != SYSTEM_SIGNER_FINGERPRINT):
        raise ValueError("generator-route v5 source provenance identity is malformed")
    verify_v4_system_provenance(runtime, system, rows, allow_v9=True, encoded_paths=encoded_paths)
    rows_by_path = {row["path"]: row for row in rows}
    evidence_row = rows_by_path.get(SYSTEM_SOURCE_EVIDENCE_PATH)
    if (not isinstance(evidence_row, dict) or evidence_row["sha256"] != system["sourceEvidenceSha256"] or
            evidence_row["bytes"] < 1 or evidence_row["bytes"] > 256 * 1024 * 1024):
        raise ValueError("generator-route v5 source evidence is not bound by runtime inventory")
    manifest_path = runtime.joinpath(*PurePosixPath(SYSTEM_MANIFEST_PATH).parts)
    evidence_path = runtime.joinpath(*PurePosixPath(SYSTEM_SOURCE_EVIDENCE_PATH).parts)
    receipt_path = runtime.joinpath(*PurePosixPath(SYSTEM_RECEIPT_PATH).parts)
    if (digest(evidence_path) != system["sourceEvidenceSha256"] or
            digest(manifest_path) != system["manifestSha256"] or
            digest(receipt_path) != system["receiptSha256"]):
        raise ValueError("generator-route v5 source provenance changed during validation")
    receipt = json.loads(receipt_path.read_bytes(), object_pairs_hook=unique_object)
    if (not isinstance(receipt, dict) or receipt.get("schema") != SYSTEM_ACQUISITION_V9 or
            receipt.get("sourceEvidenceSha256") != system["sourceEvidenceSha256"] or
            receipt.get("sourceSnapshotSha256") != system["sourceSnapshotSha256"] or
            receipt.get("repositorySignerFingerprint") != system["repositorySignerFingerprint"]):
        raise ValueError("generator-route v5 source evidence receipt pins disagree")
    verifier = Path(__file__).with_name("verify-csharp-hls-route-system-runtime-source.py")
    result = subprocess.run([sys.executable, str(verifier), "--snapshot", str(evidence_path),
                             "--manifest", str(manifest_path)],
                            capture_output=True, text=True, timeout=300, check=False)
    if result.returncode != 0:
        raise ValueError("generator-route v5 signed source evidence refused: " + result.stderr.strip()[:512])
    if (digest(evidence_path) != system["sourceEvidenceSha256"] or
            digest(manifest_path) != system["manifestSha256"] or
            digest(receipt_path) != system["receiptSha256"]):
        raise ValueError("generator-route v5 source provenance changed while signature evidence was verified")
    verified = json.loads(result.stdout, object_pairs_hook=unique_object)
    if (not isinstance(verified, dict) or
            set(verified) != {"status", "sourceSnapshotSha256", "packageManifestSha256",
                              "packageCount", "repositoryCount", "indexCount"} or
            verified.get("status") != "Verified" or
            verified.get("sourceSnapshotSha256") != system["sourceSnapshotSha256"] or
            verified.get("packageManifestSha256") != system["manifestSha256"] or
            verified.get("packageCount") != len(json.loads(manifest_path.read_bytes(), object_pairs_hook=unique_object)["packages"]) or
            verified.get("repositoryCount") != 2 or verified.get("indexCount") != 3):
        raise ValueError("generator-route v5 signed source evidence identity differs from its receipt and manifest")


def verify_v6_package_file_inventory(runtime: Path, system: dict, python: dict, rows: list[dict],
                                     encoded_paths: bool = False):
    inventory_path = system.get("packageFileInventoryPath")
    inventory_sha = system.get("packageFileInventorySha256")
    if (inventory_path != SYSTEM_PACKAGE_FILE_INVENTORY_PATH or
            not isinstance(inventory_sha, str) or not SHA.fullmatch(inventory_sha)):
        raise ValueError("generator-route v6 package-file inventory identity is malformed")
    runtime_rows = {row["path"]: row for row in rows}
    inventory_row = runtime_rows.get(SYSTEM_PACKAGE_FILE_INVENTORY_PATH)
    if (inventory_row is None or inventory_row["sha256"] != inventory_sha.lower() or
            inventory_row["bytes"] < 1 or inventory_row["bytes"] > MAX_LOCK_BYTES):
        raise ValueError("generator-route v6 package-file inventory is not bound by runtime inventory")
    path = runtime.joinpath(*PurePosixPath(SYSTEM_PACKAGE_FILE_INVENTORY_PATH).parts)
    inventory_bytes = path.read_bytes()
    if len(inventory_bytes) != inventory_row["bytes"] or digest(path) != inventory_sha.lower():
        raise ValueError("generator-route v6 package-file inventory changed during validation")
    doc = json.loads(inventory_bytes, object_pairs_hook=unique_object)
    expected = {"schema", "distribution", "release", "architecture", "files"}
    if (not isinstance(doc, dict) or set(doc) != expected or
            doc.get("schema") != SYSTEM_PACKAGE_FILE_INVENTORY_SCHEMA or
            doc.get("distribution") != system["distribution"] or
            doc.get("release") != system["release"] or
            doc.get("architecture") != system["architecture"] or
            json.dumps(doc, ensure_ascii=False, separators=(",", ":")).encode("utf-8") != inventory_bytes):
        raise ValueError("generator-route v6 package-file inventory schema or canonical encoding is invalid")
    files = doc["files"]
    if not isinstance(files, list) or not files or len(files) > 30_000:
        raise ValueError("generator-route v6 package-file inventory count is invalid")
    inventory = {}
    total = 0
    previous = ""
    for item in files:
        if not isinstance(item, dict) or set(item) != {"path", "bytes", "sha256", "executable"}:
            raise ValueError("generator-route v6 package-file inventory row fields are invalid")
        relative, size, sha, executable = (item["path"], item["bytes"], item["sha256"], item["executable"])
        if not isinstance(relative, str):
            raise ValueError("generator-route v6 package-file inventory row path is malformed")
        if encoded_paths:
            try:
                _PUBLISHER.encode_portable_posix_path(relative)
            except ValueError as error:
                raise ValueError("generator-route v7 package-file inventory path is not canonical POSIX UTF-8") from error
        if (any(part in ("", ".", "..") for part in relative.split("/")) or
                (not encoded_paths and not RELATIVE.fullmatch(relative)) or
                (previous and relative.encode("utf-8") <= previous.encode("utf-8")) or
                not isinstance(size, int) or isinstance(size, bool) or not 0 <= size <= MAX_FILE_BYTES or
                not isinstance(sha, str) or not re.fullmatch(r"[0-9a-f]{64}", sha) or
                not isinstance(executable, bool)):
            raise ValueError("generator-route v6 package-file inventory row is malformed or unordered")
        inventory[relative] = item
        total += size
        if total > MAX_TOTAL_BYTES:
            raise ValueError("generator-route v6 package-file inventory exceeds the aggregate byte bound")
        previous = relative
    tree_sha = hashlib.sha256(json.dumps(files, ensure_ascii=False, separators=(",", ":")).encode("utf-8")).hexdigest()
    if tree_sha != system["treeSha256"]:
        raise ValueError("generator-route v6 package-file inventory does not reproduce the acquisition tree SHA")
    system_lock_path = runtime.joinpath(*PurePosixPath(system["lockPath"]).parts)
    system_lock = json.loads(system_lock_path.read_bytes(), object_pairs_hook=unique_object)
    if not isinstance(system_lock, list):
        raise ValueError("generator-route v6 system lock is not a file-entry array")
    for row in system_lock:
        if not isinstance(row, dict) or set(row) != {"path", "length", "sha256"}:
            raise ValueError("generator-route v6 system lock row fields are invalid")
        raw_path = locked_path(row["path"], encoded_paths)
        covered = inventory.get(raw_path)
        if (covered is None or covered["bytes"] != row["length"] or
                covered["sha256"] != row["sha256"].lower()):
            raise ValueError("generator-route v6 system lock row is not covered by the package-file inventory: " +
                             str(row.get("path")))
    route_rows = {row["path"]: row for row in rows}
    python_paths = python.get("filePaths") if isinstance(python, dict) else None
    if not isinstance(python_paths, list) or not python_paths:
        raise ValueError("generator-route v6 Python closure paths are malformed")
    if "usr/bin/python3" not in python_paths:
        raise ValueError("generator-route v6 Python closure omits executable usr/bin/python3")
    for relative in python_paths:
        package_file = inventory.get(locked_path(relative, encoded_paths)) if isinstance(relative, str) else None
        route_file = route_rows.get(relative) if isinstance(relative, str) else None
        if (package_file is None or route_file is None or
                package_file["bytes"] != route_file["bytes"] or
                package_file["sha256"] != route_file["sha256"].lower()):
            raise ValueError("generator-route v6 Python file is not covered by the package-file inventory: " +
                             str(relative))
        expected_executable = relative == "usr/bin/python3"
        if route_file["executable"] is not expected_executable:
            raise ValueError("generator-route v6 Python executable mode violates route policy: " + str(relative))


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
    v1_fields = {"schema", "runtime", "rid", "sourceSnapshotSha256", "fileCount", "totalBytes", "files"}
    v2_fields = {"schema", "runtime", "rid", "sourceHead", "sourceSnapshotSha256",
                 "producerImageSha256", "components", "fileCount", "totalBytes", "files"}
    v3_fields = v2_fields
    v4_fields = v2_fields
    v5_fields = v2_fields
    v6_fields = v2_fields
    v7_fields = v2_fields | {"pathEncoding"}
    v8_fields = v7_fields
    v9_fields = v7_fields
    schema = doc.get("schema") if isinstance(doc, dict) else None
    expected_fields = (v1_fields if schema == SCHEMA_V1 else v2_fields if schema == SCHEMA_V2 else
                       v3_fields if schema == SCHEMA_V3 else v4_fields if schema == SCHEMA_V4 else
                       v5_fields if schema == SCHEMA_V5 else v6_fields if schema == SCHEMA_V6 else
                       v7_fields if schema == SCHEMA_V7 else v8_fields if schema == SCHEMA_V8 else
                       v9_fields if schema == SCHEMA_V9 else set())
    if (not isinstance(doc, dict) or set(doc) != expected_fields or schema not in (SCHEMA_V1, SCHEMA_V2, SCHEMA_V3, SCHEMA_V4, SCHEMA_V5, SCHEMA_V6, SCHEMA_V7, SCHEMA_V8, SCHEMA_V9) or
            doc.get("runtime") != "csharp-hls-generator-route-runtime" or doc.get("rid") != "linux-x64" or
            not isinstance(doc.get("sourceSnapshotSha256"), str) or
            not SHA.fullmatch(doc["sourceSnapshotSha256"])):
        raise ValueError("unsupported generator-route runtime lock contract")
    encoded_paths = schema in (SCHEMA_V7, SCHEMA_V8, SCHEMA_V9)
    if encoded_paths and doc.get("pathEncoding") != PATH_ENCODING_V1:
        raise ValueError("generator-route v7/v8 path encoding is unsupported")
    if schema in (SCHEMA_V2, SCHEMA_V3, SCHEMA_V4, SCHEMA_V5, SCHEMA_V6, SCHEMA_V7, SCHEMA_V8, SCHEMA_V9):
        components = doc["components"]
        if (not isinstance(doc["sourceHead"], str) or not re.fullmatch(r"[0-9a-f]{40}", doc["sourceHead"]) or
                not isinstance(doc["producerImageSha256"], str) or not SHA.fullmatch(doc["producerImageSha256"]) or
                not isinstance(components, dict) or set(components) != ({"core", "capture", "system", "python", "cgroupHelper"} if schema == SCHEMA_V9 else {"core", "capture", "system", "python"})):
            raise ValueError("generator-route v2 producer/source/component identities are malformed")
        core, capture, system, python = (components[name] for name in ("core", "capture", "system", "python"))
        core_fields = {"lockSha256", "sourceHead", "sourceSnapshotSha256"}
        if schema == SCHEMA_V3 or (schema in (SCHEMA_V4, SCHEMA_V5, SCHEMA_V6, SCHEMA_V7, SCHEMA_V8, SCHEMA_V9) and isinstance(core, dict) and "buildToolchain" in core):
            core_fields.add("buildToolchain")
        system_fields = ({"lockSha256", "lockPath", "manifestSha256", "manifestPath", "receiptSha256",
                          "receiptPath", "treeSha256", "distribution", "release", "architecture"}
                         if schema == SCHEMA_V4 else
                         {"lockSha256", "lockPath", "manifestSha256", "manifestPath", "receiptSha256",
                          "receiptPath", "treeSha256", "distribution", "release", "architecture",
                          "sourceEvidenceSha256", "sourceEvidencePath", "sourceSnapshotSha256",
                          "repositorySignerFingerprint"} if schema == SCHEMA_V5 else
                         {"lockSha256", "lockPath", "manifestSha256", "manifestPath", "receiptSha256",
                          "receiptPath", "treeSha256", "distribution", "release", "architecture",
                          "sourceEvidenceSha256", "sourceEvidencePath", "sourceSnapshotSha256",
                          "repositorySignerFingerprint", "packageFileInventoryPath",
                         "packageFileInventorySha256"} if schema in (SCHEMA_V6, SCHEMA_V7) else
                         ({"lockSha256", "lockPath", "manifestSha256", "manifestPath", "receiptSha256",
                           "receiptPath", "treeSha256", "distribution", "release", "architecture",
                           "sourceEvidenceSha256", "sourceEvidencePath", "sourceSnapshotSha256",
                           "repositorySignerFingerprint", "packageFileInventoryPath",
                           "packageFileInventorySha256"} if schema in (SCHEMA_V8, SCHEMA_V9) and isinstance(system, dict) and
                          (schema == SCHEMA_V9 or "sourceEvidenceSha256" in system) else {"lockSha256"}))
        capture_fields = {"lockSha256", "sdkVersion", "acquisitionReceiptSha256", "manifestSha256", "treeSha256"}
        if schema in (SCHEMA_V8, SCHEMA_V9):
            capture_fields |= {"fileCount", "totalBytes"}
        if (not isinstance(core, dict) or set(core) != core_fields or
                not isinstance(capture, dict) or set(capture) != capture_fields or
                not isinstance(system, dict) or set(system) != system_fields or
                not isinstance(python, dict) or set(python) != {"closureSha256", "filePaths"}):
            raise ValueError("generator-route v2 component identity fields are malformed")
        for digest_field in ("lockSha256", "sourceSnapshotSha256"):
            if not isinstance(core.get(digest_field), str) or not SHA.fullmatch(core[digest_field]):
                raise ValueError("generator-route v2 Core component digest is malformed")
        if (core["sourceHead"] != doc["sourceHead"] or
                core["sourceSnapshotSha256"] != doc["sourceSnapshotSha256"] or
                capture["sdkVersion"] != "11.0.100"):
            raise ValueError("generator-route v2 component identities disagree with top-level pins")
        if schema in (SCHEMA_V8, SCHEMA_V9) and (type(capture["fileCount"]) is not int or capture["fileCount"] < 1 or
                type(capture["totalBytes"]) is not int or capture["totalBytes"] < 1):
            raise ValueError("generator-route v8 capture component counters are malformed")
        if schema == SCHEMA_V3 or (schema in (SCHEMA_V4, SCHEMA_V5, SCHEMA_V6, SCHEMA_V7, SCHEMA_V8, SCHEMA_V9) and "buildToolchain" in core):
            toolchain = core["buildToolchain"]
            expected_toolchain = {"schema", "sdkVersion", "sdkTreeSha256", "sdkFileCount", "sdkTotalBytes",
                                  "sdkArchiveSha512Expected", "acquisitionManifestSha256Expected",
                                  "globalJsonSha256", "publishProfile"}
            if schema in (SCHEMA_V8, SCHEMA_V9):
                expected_toolchain.add("captureAcquisition")
                binding = toolchain.get("captureAcquisition") if isinstance(toolchain, dict) else None
                binding_fields = {"lockSha256", "receiptSha256", "manifestSha256", "treeSha256",
                                  "fileCount", "totalBytes"}
                if (not isinstance(binding, dict) or set(binding) != binding_fields or
                        any(not isinstance(binding.get(name), str) or not SHA.fullmatch(binding[name])
                            for name in ("lockSha256", "receiptSha256", "manifestSha256", "treeSha256")) or
                        type(binding.get("fileCount")) is not int or not 1 <= binding["fileCount"] <= 20_000 or
                        type(binding.get("totalBytes")) is not int or
                        not 1 <= binding["totalBytes"] <= 4 * 1024 * 1024 * 1024):
                    raise ValueError("generator-route v8 Core capture-acquisition binding is malformed")
            if (not isinstance(toolchain, dict) or set(toolchain) != expected_toolchain or
                    toolchain.get("schema") != ("circuitweave.csharp-hls-build-toolchain/v2"
                        if schema in (SCHEMA_V8, SCHEMA_V9) else "circuitweave.csharp-hls-build-toolchain/v1") or
                    toolchain.get("sdkVersion") != "11.0.100" or
                    not isinstance(toolchain.get("sdkTreeSha256"), str) or
                    not re.fullmatch(r"[0-9a-f]{64}", toolchain["sdkTreeSha256"]) or
                    not isinstance(toolchain.get("sdkFileCount"), int) or isinstance(toolchain["sdkFileCount"], bool) or
                    not 1 <= toolchain["sdkFileCount"] <= 30_000 or
                    not isinstance(toolchain.get("sdkTotalBytes"), int) or isinstance(toolchain["sdkTotalBytes"], bool) or
                    not 0 < toolchain["sdkTotalBytes"] <= 4 * 1024 * 1024 * 1024 or
                    toolchain.get("sdkArchiveSha512Expected") !=
                    "1bec9cca2ec689b1e80245b84f2b53c9441d1aa6daccf2ceb27490768bffa95954fa585bd275def31069d874d543d9ba9e6591fe9ade2dbd9f34ec5c0fd0050c" or
                    toolchain.get("acquisitionManifestSha256Expected") !=
                    "1180acf4ed473ee1356761872b0b0394ef6dc42084a457846bab79dffbc9c6ee" or
                    not isinstance(toolchain.get("globalJsonSha256"), str) or
                    not SHA.fullmatch(toolchain["globalJsonSha256"]) or
                    toolchain.get("publishProfile") != "release-linux-x64-self-contained-v1"):
                raise ValueError("generator-route v3 Core build-toolchain metadata is malformed or tampered")
        system_digest_fields = (("lockSha256", "manifestSha256", "receiptSha256", "treeSha256")
                                if schema == SCHEMA_V4 else
                                ("lockSha256", "manifestSha256", "receiptSha256", "treeSha256",
                                 "sourceEvidenceSha256", "sourceSnapshotSha256") if schema == SCHEMA_V5 else
                                ("lockSha256", "manifestSha256", "receiptSha256", "treeSha256",
                                 "sourceEvidenceSha256", "sourceSnapshotSha256", "packageFileInventorySha256")
                                if schema in (SCHEMA_V6, SCHEMA_V7) else
                                tuple(name for name in ("lockSha256", "manifestSha256", "receiptSha256", "treeSha256",
                                                       "sourceEvidenceSha256", "sourceSnapshotSha256",
                                                       "packageFileInventorySha256") if name in system)
                                if schema in (SCHEMA_V8, SCHEMA_V9) else ("lockSha256",))
        for value in (capture["lockSha256"], capture["acquisitionReceiptSha256"],
                      capture["manifestSha256"], capture["treeSha256"],
                      *(system[field] for field in system_digest_fields), python["closureSha256"]):
            if not isinstance(value, str) or not SHA.fullmatch(value):
                raise ValueError("generator-route v2 component digest is malformed")
        if schema in (SCHEMA_V4, SCHEMA_V5, SCHEMA_V6, SCHEMA_V7) or (
                schema in (SCHEMA_V8, SCHEMA_V9) and "manifestSha256" in system):
            if (system["lockPath"] != SYSTEM_LOCK_PATH or system["manifestPath"] != SYSTEM_MANIFEST_PATH or
                    system["receiptPath"] != SYSTEM_RECEIPT_PATH or
                    not isinstance(system["distribution"], str) or not re.fullmatch(r"[a-z][a-z0-9-]{1,31}", system["distribution"]) or
                    not isinstance(system["release"], str) or not re.fullmatch(r"[0-9][A-Za-z0-9.~-]{0,31}", system["release"]) or
                    not isinstance(system["architecture"], str) or not re.fullmatch(r"[a-z0-9][a-z0-9-]{0,31}", system["architecture"])):
                raise ValueError("generator-route system acquisition identity is malformed")
        if (schema in (SCHEMA_V5, SCHEMA_V6, SCHEMA_V7) or
                (schema in (SCHEMA_V8, SCHEMA_V9) and "sourceEvidenceSha256" in system)) and (
                system["sourceEvidencePath"] != SYSTEM_SOURCE_EVIDENCE_PATH or
                system["repositorySignerFingerprint"] != SYSTEM_SIGNER_FINGERPRINT or
                system["release"] != "26.04" or system["distribution"] != "ubuntu"):
            raise ValueError("generator-route v5 source evidence identity is malformed")
        if (not isinstance(python["filePaths"], list) or not python["filePaths"] or
                any(not isinstance(path, str) or
                    not (ENCODED_RELATIVE if encoded_paths else RELATIVE).fullmatch(path)
                    for path in python["filePaths"]) or
                python["filePaths"] != sorted(set(python["filePaths"]))):
            raise ValueError("generator-route v2 Python closure paths are malformed")
    rows = doc["files"]
    maximum_files = MAX_FILES_V7 if encoded_paths else MAX_FILES
    if not isinstance(rows, list) or not rows or len(rows) > maximum_files or doc["fileCount"] != len(rows):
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
        if not isinstance(relative, str):
            raise ValueError("runtime lock entry path is malformed")
        if encoded_paths:
            if not ENCODED_RELATIVE.fullmatch(relative):
                raise ValueError("generator-route v7 runtime path is not percent-encoded")
        if (any(part in ("", ".", "..") for part in relative.split("/")) or
                (not encoded_paths and not RELATIVE.fullmatch(relative)) or
                (previous and relative <= previous) or relative in files or
                not isinstance(size, int) or isinstance(size, bool) or not 0 <= size <= MAX_FILE_BYTES or
                not isinstance(sha, str) or not SHA.fullmatch(sha) or not isinstance(executable, bool)):
            raise ValueError("runtime lock contains an invalid or unsorted file entry")
        previous = relative
        files.add(relative)
        total += size
        if total > MAX_TOTAL_BYTES:
            raise ValueError("runtime closure exceeds its aggregate byte bound")
        raw_relative = locked_path(relative, encoded_paths)
        path = runtime.joinpath(*PurePosixPath(raw_relative).parts)
        info = path.lstat()
        if not stat.S_ISREG(info.st_mode) or info.st_size != size or digest(path) != sha.lower():
            raise ValueError(f"runtime file differs from its lock: {relative}")
    if doc["totalBytes"] != total:
        raise ValueError("runtime lock aggregate byte count is invalid")
    if schema == SCHEMA_V4:
        verify_v4_system_provenance(runtime, doc["components"]["system"], rows)
    if schema in (SCHEMA_V5, SCHEMA_V6, SCHEMA_V7) or (schema in (SCHEMA_V8, SCHEMA_V9) and
            "sourceEvidenceSha256" in doc["components"]["system"]):
        verify_v5_source_provenance(runtime, doc["components"]["system"], rows,
                                    encoded_paths=encoded_paths)
    if schema in (SCHEMA_V6, SCHEMA_V7) or (schema in (SCHEMA_V8, SCHEMA_V9) and
            "packageFileInventorySha256" in doc["components"]["system"]):
        verify_v6_package_file_inventory(runtime, doc["components"]["system"],
                                         doc["components"]["python"], rows, encoded_paths=encoded_paths)
    if schema in (SCHEMA_V2, SCHEMA_V3, SCHEMA_V4, SCHEMA_V5, SCHEMA_V6, SCHEMA_V7, SCHEMA_V8, SCHEMA_V9):
        rows_by_path = {row["path"]: row for row in rows}
        image_rows = sorted((row for row in rows if row["path"].startswith("core/")), key=lambda row: row["path"][5:])
        if not image_rows or any(row["sha256"] != row["sha256"].lower() for row in image_rows):
            raise ValueError("generator-route v2 Core image rows are absent or noncanonical")
        inventory = "\n".join(row["path"][5:] + "\t" + str(row["bytes"]) + "\t" + row["sha256"]
                              for row in image_rows)
        image = hashlib.sha256(("circuitweave-csharp-hls-producer-image/v1\n" +
                                doc["sourceSnapshotSha256"].upper() + "\n" + inventory + "\n").encode("utf-8")).hexdigest()
        if image != doc["producerImageSha256"]:
            raise ValueError("generator-route v2 producer image identity does not match its locked Core rows")
        python_paths = doc["components"]["python"]["filePaths"]
        if any(path not in rows_by_path for path in python_paths):
            raise ValueError("generator-route v2 Python closure references an unlocked file")
        python_inventory = [{"path": path, "bytes": rows_by_path[path]["bytes"],
                             "sha256": rows_by_path[path]["sha256"]} for path in python_paths]
        python_sha = hashlib.sha256(json.dumps(python_inventory, ensure_ascii=False,
                                                separators=(",", ":")).encode("utf-8")).hexdigest()
        if python_sha != doc["components"]["python"]["closureSha256"]:
            raise ValueError("generator-route v2 Python closure identity does not match its locked files")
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
            relative = path.relative_to(runtime).as_posix()
            actual.add(_PUBLISHER.encode_portable_posix_path(relative) if encoded_paths else relative)
            if len(actual) > maximum_files:
                raise ValueError("runtime closure exceeds its versioned file-count bound")
    if actual != files:
        extra, missing = sorted(actual - files), sorted(files - actual)
        raise ValueError(f"runtime closure differs from lock (extra={extra[:3]}, missing={missing[:3]})")
    if schema in (SCHEMA_V8, SCHEMA_V9):
        core = doc["components"]["core"]
        capture = doc["components"]["capture"]
        toolchain = core["buildToolchain"]
        binding = toolchain["captureAcquisition"]
        if (binding["lockSha256"] != capture["lockSha256"] or
                binding["receiptSha256"] != capture["acquisitionReceiptSha256"] or
                binding["manifestSha256"] != capture["manifestSha256"] or
                binding["treeSha256"] != capture["treeSha256"] or
                binding["fileCount"] != capture["fileCount"] or
                binding["totalBytes"] != capture["totalBytes"]):
            raise ValueError("generator-route v8 Core capture-acquisition pins disagree with the capture component")
        capture_rows = []
        sdk_rows = []
        for row in rows:
            raw_path = locked_path(row["path"], encoded_paths)
            prefix = "capture/dotnet/"
            if not raw_path.startswith(prefix):
                continue
            capture_path = raw_path[len(prefix):]
            capture_rows.append({"path": capture_path, "bytes": row["bytes"],
                                 "sha256": row["sha256"], "executable": row["executable"]})
            sdk_prefix = "sdk/11.0.100/"
            if capture_path.startswith(sdk_prefix):
                sdk_rows.append({"path": capture_path[len(sdk_prefix):], "kind": "file",
                                 "bytes": row["bytes"], "sha256": row["sha256"],
                                 "executable": row["executable"]})
        capture_rows.sort(key=lambda row: row["path"].encode("utf-8"))
        capture_tree = hashlib.sha256(json.dumps(capture_rows, ensure_ascii=False,
            separators=(",", ":")).encode("utf-8")).hexdigest()
        capture_total = sum(row["bytes"] for row in capture_rows)
        if (len(capture_rows) != capture["fileCount"] or capture_total != capture["totalBytes"] or
                capture_tree != capture["treeSha256"]):
            raise ValueError("generator-route v8 capture rows do not match the acquisition tree identity")
        sdk_rows.sort(key=lambda row: row["path"].encode("utf-8"))
        sdk_tree = hashlib.sha256(b"circuitweave-csharp-hls-sdk-tree/v1\n" +
            json.dumps(sdk_rows, ensure_ascii=False, separators=(",", ":")).encode("utf-8")).hexdigest()
        if (sdk_tree != toolchain["sdkTreeSha256"] or len(sdk_rows) != toolchain["sdkFileCount"] or
                sum(row["bytes"] for row in sdk_rows) != toolchain["sdkTotalBytes"]):
            raise ValueError("generator-route v8 Core SDK tree differs from the acquired capture SDK")
    if schema == SCHEMA_V9:
        verify_cgroup_helper_component(runtime, doc["components"]["cgroupHelper"], rows, encoded_paths)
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
                raw_relative = locked_path(row["path"], doc["schema"] in (SCHEMA_V7, SCHEMA_V8, SCHEMA_V9))
                relative = PurePosixPath(raw_relative)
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
    except (OSError, ValueError, TypeError, KeyError, json.JSONDecodeError, subprocess.SubprocessError) as error:
        print(json.dumps({"status": "Refused", "code": "CWHLS4004", "message": str(error)},
                         separators=(",", ":")), file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
