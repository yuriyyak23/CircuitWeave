#!/usr/bin/env python3
"""Compose the exact Core, capture SDK and Linux host closure used by Studio's generator route."""

import argparse
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import re
import shutil
import stat
import subprocess
import sys
import tempfile

SCHEMA_V2 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v2"
SCHEMA_V3 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v3"
SCHEMA_V4 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v4"
SCHEMA_V5 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v5"
SCHEMA_V6 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v6"
SCHEMA_V7 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v7"
SCHEMA_V8 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v8"
SCHEMA_V9 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v9"
PATH_ENCODING = "percent-utf8-upper-hex-v1"
SYSTEM_LOCK_PATH = "provenance/system-runtime/system-lock.json"
SYSTEM_MANIFEST_PATH = "provenance/system-runtime/inputs.v1.json"
SYSTEM_RECEIPT_PATH = "provenance/system-runtime/acquisition-receipt.json"
SYSTEM_SOURCE_EVIDENCE_PATH = "provenance/system-runtime/source-evidence.tar.gz"
SYSTEM_PACKAGE_FILE_INVENTORY_PATH = "provenance/system-runtime/package-file-inventory.v1.json"
SYSTEM_PACKAGE_FILE_INVENTORY_SCHEMA = "circuitweave.csharp-hls-route-system-runtime-file-inventory/v1"
CGROUP_HELPER_LOCK_NAME = "csharp-hls-cgroup-helper-runtime-lock.v1.json"
CGROUP_HELPER_LOCK_PATH = "provenance/cw-cgroup-dir/" + CGROUP_HELPER_LOCK_NAME
CGROUP_HELPER_LOCK_SCHEMA = "circuitweave.csharp-hls-route-cgroup-helper-runtime-lock/v1"
CGROUP_HELPER_RECEIPT_SCHEMA = "circuitweave.csharp-hls-route-cgroup-helper-build-receipt/v1"
CGROUP_HELPER_PIN_PATH = Path(__file__).with_name("pins") / "csharp-hls-route-cgroup-helper-inputs.v1.json"
_CGROUP_HELPER_BUILD_PATH = Path(__file__).with_name("build-csharp-hls-route-cgroup-helper.py")
_CGROUP_HELPER_BUILD_SPEC = importlib.util.spec_from_file_location("cwhls_route_cgroup_helper_build", _CGROUP_HELPER_BUILD_PATH)
_CGROUP_HELPER_BUILD = importlib.util.module_from_spec(_CGROUP_HELPER_BUILD_SPEC)
_CGROUP_HELPER_BUILD_SPEC.loader.exec_module(_CGROUP_HELPER_BUILD)
_ACQUIRER_PATH = Path(__file__).with_name("acquire-csharp-hls-route-system-runtime.py")
_ACQUIRER_SPEC = importlib.util.spec_from_file_location("cwhls_route_system_acquirer", _ACQUIRER_PATH)
_ACQUIRER = importlib.util.module_from_spec(_ACQUIRER_SPEC)
_ACQUIRER_SPEC.loader.exec_module(_ACQUIRER)
_SOURCE_VERIFIER_PATH = Path(__file__).with_name("verify-csharp-hls-route-system-runtime-source.py")
_SOURCE_VERIFIER_SPEC = importlib.util.spec_from_file_location("cwhls_route_system_source_verifier", _SOURCE_VERIFIER_PATH)
_SOURCE_VERIFIER = importlib.util.module_from_spec(_SOURCE_VERIFIER_SPEC)
_SOURCE_VERIFIER_SPEC.loader.exec_module(_SOURCE_VERIFIER)
MAX_FILES = 10_000
MAX_FILES_V7 = 30_000
MAX_FILE_BYTES = 512 * 1024 * 1024
MAX_TOTAL_BYTES = 8 * 1024 * 1024 * 1024
MAX_LOCK_BYTES = 8 * 1024 * 1024
_PORTABLE_PATH_BYTE = re.compile(rb"[A-Za-z0-9._+-]")
_UPPER_HEX = frozenset("0123456789ABCDEF")
EXECUTABLES = {
    "usr/bin/python3", "capture/dotnet/dotnet", "usr/bin/bwrap",
    "usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2", "usr/bin/dash", "usr/bin/cw-cgroup-dir",
    "usr/bin/systemctl", "core/CircuitWeave.Cli",
    "core/tools/linux/run-csharp-hls-generator-observe.py",
}
REQUIRED = EXECUTABLES | {
    "usr/lib/x86_64-linux-gnu/systemd/libsystemd-shared-259.so",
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


def encode_portable_posix_path(raw: str) -> str:
    """Encode a POSIX UTF-8 path into the route lock's portable path alphabet."""
    if not isinstance(raw, str) or not raw or raw.startswith("/") or "\0" in raw:
        raise ValueError("POSIX lock path is empty, absolute or contains NUL")
    encoded_components = []
    for component in raw.split("/"):
        if component in ("", ".", ".."):
            raise ValueError("POSIX lock path contains an empty or traversal component")
        try:
            data = component.encode("utf-8", errors="strict")
        except UnicodeEncodeError as error:
            raise ValueError("POSIX lock path is not valid UTF-8") from error
        encoded = []
        for value in data:
            byte = bytes((value,))
            if _PORTABLE_PATH_BYTE.fullmatch(byte):
                encoded.append(chr(value))
            else:
                encoded.append(f"%{value:02X}")
        encoded_components.append("".join(encoded))
    return "/".join(encoded_components)


def decode_portable_posix_path(encoded: str) -> str:
    """Decode only canonical uppercase percent-encoded UTF-8 POSIX lock paths."""
    if not isinstance(encoded, str) or not encoded or encoded.startswith("/") or "\\" in encoded:
        raise ValueError("encoded POSIX lock path is empty, absolute or contains a raw backslash")
    decoded_components = []
    for component in encoded.split("/"):
        if not component:
            raise ValueError("encoded POSIX lock path contains an empty component")
        data = bytearray()
        index = 0
        while index < len(component):
            character = component[index]
            if character == "%":
                if (index + 2 >= len(component) or component[index + 1] not in _UPPER_HEX or
                        component[index + 2] not in _UPPER_HEX):
                    raise ValueError("encoded POSIX lock path contains a malformed or noncanonical escape")
                data.append(int(component[index + 1:index + 3], 16))
                index += 3
                continue
            value = ord(character)
            if value > 0x7F or not _PORTABLE_PATH_BYTE.fullmatch(bytes((value,))):
                raise ValueError("encoded POSIX lock path contains an unescaped byte")
            data.append(value)
            index += 1
        try:
            decoded = data.decode("utf-8", errors="strict")
        except UnicodeDecodeError as error:
            raise ValueError("encoded POSIX lock path is not valid UTF-8") from error
        if decoded in ("", ".", "..") or "\0" in decoded or "/" in decoded:
            raise ValueError("encoded POSIX lock path decodes to an unsafe component")
        decoded_components.append(decoded)
    result = "/".join(decoded_components)
    if encode_portable_posix_path(result) != encoded:
        raise ValueError("encoded POSIX lock path is not canonical")
    return result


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


def verify_cgroup_helper_bundle(root: Path, expected_lock_sha256: str,
                                pin_path: Path | None = None):
    """Use the builder's strict verifier as the single source of helper-bundle validation."""
    pin_path = pin_path or CGROUP_HELPER_PIN_PATH
    try:
        lock, validated_rows = _CGROUP_HELPER_BUILD.verify_bundle(root, expected_lock_sha256, pin_path)
    except _CGROUP_HELPER_BUILD.Refused as error:
        raise ValueError(str(error)) from error
    helper_root = root.resolve(strict=True)
    mapped = []
    for row in validated_rows:
        relative = row["path"]
        source = helper_root.joinpath(*relative.split("/"))
        mapped.append((relative, source, row["bytes"], row["sha256"], relative == lock["binaryPath"]))
    lock_source = helper_root / CGROUP_HELPER_LOCK_NAME
    mapped.append((CGROUP_HELPER_LOCK_PATH, lock_source, lock_source.stat().st_size,
                   expected_lock_sha256, False))
    component = {"lockSha256": expected_lock_sha256, "lockPath": CGROUP_HELPER_LOCK_PATH,
        "sourceCommit": lock["sourceCommit"], "sourceSnapshotSha256": lock["sourceSnapshotSha256"],
        "sourceSha256": lock["sourceSha256"], "licenseSha256": lock["licenseSha256"],
        "buildReceiptSha256": lock["buildReceiptSha256"],
        "toolchainIdentitySha256": lock["toolchainIdentitySha256"],
        "binaryPath": lock["binaryPath"], "binarySha256": lock["binarySha256"],
        "binaryBytes": lock["binaryBytes"], "fileCount": lock["fileCount"],
        "totalBytes": lock["totalBytes"]}
    return component, mapped


def verify_system_acquisition(manifest_path: Path, acquired_root: Path,
                              source_evidence_path: Path | None = None,
                              required_system_rows: list[tuple] | None = None,
                              verified_inventory_out: list[dict] | None = None,
                              path_encoding: str | None = None):
    manifest, manifest_bytes = _ACQUIRER.load_manifest(manifest_path)
    receipt_path = acquired_root / _ACQUIRER.RECEIPT_FILENAME
    info = receipt_path.lstat()
    if not stat.S_ISREG(info.st_mode) or info.st_size < 1 or info.st_size > 1024 * 1024:
        raise ValueError("system acquisition receipt must be a bounded regular file")
    receipt_bytes = receipt_path.read_bytes()
    if len(receipt_bytes) != info.st_size:
        raise ValueError("system acquisition receipt changed while being read")
    receipt = json.loads(receipt_bytes.decode("utf-8"), object_pairs_hook=unique_object)
    base_receipt_fields = {"schema", "manifestSha256", "distribution", "release", "architecture",
                           "dpkgDebVersion", "treeSha256", "fileCount", "totalBytes", "packages"}
    receipt_schema = receipt.get("schema") if isinstance(receipt, dict) else None
    provenance_fields = {"sourceEvidenceSha256", "sourceSnapshotSha256", "repositorySignerFingerprint"}
    expected_fields = (base_receipt_fields if receipt_schema == _ACQUIRER.RECEIPT_SCHEMA else
                       base_receipt_fields | {"omittedDanglingManSymlinkCount", "omittedDanglingManSymlinks"}
                       if receipt_schema == _ACQUIRER.RECEIPT_SCHEMA_V2 else
                       base_receipt_fields | {"omittedSymlinkCount", "omittedSymlinks"}
                       if receipt_schema in (_ACQUIRER.RECEIPT_SCHEMA_V3, _ACQUIRER.RECEIPT_SCHEMA_V4,
                                             _ACQUIRER.RECEIPT_SCHEMA_V5, _ACQUIRER.RECEIPT_SCHEMA_V6,
                                             _ACQUIRER.RECEIPT_SCHEMA_V7, _ACQUIRER.RECEIPT_SCHEMA_V8) else
                       base_receipt_fields | {"omittedSymlinkCount", "omittedSymlinks"} | provenance_fields
                       if receipt_schema == _ACQUIRER.RECEIPT_SCHEMA_V9 else None)
    if not isinstance(receipt, dict) or expected_fields is None or set(receipt) != expected_fields:
        raise ValueError("system acquisition receipt does not match the exact v1-v9 contract")
    if (receipt_schema == _ACQUIRER.RECEIPT_SCHEMA_V9) != (source_evidence_path is not None):
        raise ValueError("receipt v9 requires source evidence, and source evidence requires receipt v9")
    source_evidence = None
    if source_evidence_path is not None:
        if source_evidence_path.is_symlink():
            raise ValueError("system source evidence must not be a symlink")
        source_info = source_evidence_path.lstat()
        if not stat.S_ISREG(source_info.st_mode) or source_info.st_size < 1 or source_info.st_size > MAX_FILE_BYTES:
            raise ValueError("system source evidence must be a bounded regular file")
        source_evidence_sha = sha256(source_evidence_path)
        try:
            source_evidence = _SOURCE_VERIFIER.verify_snapshot(source_evidence_path, manifest_path)
        except (OSError, ValueError, RuntimeError, subprocess.SubprocessError) as error:
            raise ValueError("signed system source evidence failed verification") from error
        if sha256(source_evidence_path) != source_evidence_sha:
            raise ValueError("system source evidence changed while being verified")
        if (source_evidence.get("status") != "Verified" or
                source_evidence.get("packageManifestSha256") != hashlib.sha256(manifest_bytes).hexdigest() or
                receipt.get("sourceEvidenceSha256") != source_evidence_sha or
                receipt.get("sourceSnapshotSha256") != source_evidence.get("sourceSnapshotSha256") or
                receipt.get("repositorySignerFingerprint") != _SOURCE_VERIFIER.UBUNTU_ARCHIVE_FINGERPRINT):
            raise ValueError("system acquisition receipt source evidence pins do not match verified source bytes")
    manifest_sha = hashlib.sha256(manifest_bytes).hexdigest()
    if (receipt.get("manifestSha256") != manifest_sha or
            receipt.get("distribution") != manifest["distribution"] or
            receipt.get("release") != manifest["release"] or
            receipt.get("architecture") != manifest["architecture"] or
            not isinstance(receipt.get("dpkgDebVersion"), str) or not receipt["dpkgDebVersion"] or
            not isinstance(receipt.get("treeSha256"), str) or
            not re.fullmatch(r"[0-9a-f]{64}", receipt["treeSha256"])):
        raise ValueError("system acquisition receipt is not bound to the exact manifest")
    packages = receipt.get("packages")
    if not isinstance(packages, list) or len(packages) != len(manifest["packages"]):
        raise ValueError("system acquisition package rows do not match the manifest")
    package_fields = {"name", "version", "architecture", "fileName", "archiveSha256", "fileCount", "expandedBytes"}
    for pinned, observed in zip(manifest["packages"], packages):
        if (not isinstance(observed, dict) or set(observed) != package_fields or
                any(observed.get(receipt_name) != pinned[manifest_name] for receipt_name, manifest_name in (
                    ("name", "name"), ("version", "version"), ("architecture", "architecture"),
                    ("fileName", "fileName"), ("archiveSha256", "sha256"))) or
                not isinstance(observed.get("fileCount"), int) or isinstance(observed["fileCount"], bool) or
                observed["fileCount"] < 0 or not isinstance(observed.get("expandedBytes"), int) or
                isinstance(observed["expandedBytes"], bool) or observed["expandedBytes"] < 0):
            raise ValueError("system acquisition package rows do not match their manifest pins")

    omissions = []
    normalized_targets = {}
    omission_reasons = {}
    if receipt_schema in (_ACQUIRER.RECEIPT_SCHEMA_V2, _ACQUIRER.RECEIPT_SCHEMA_V3,
                          _ACQUIRER.RECEIPT_SCHEMA_V4, _ACQUIRER.RECEIPT_SCHEMA_V5,
                          _ACQUIRER.RECEIPT_SCHEMA_V6, _ACQUIRER.RECEIPT_SCHEMA_V7,
                          _ACQUIRER.RECEIPT_SCHEMA_V8, _ACQUIRER.RECEIPT_SCHEMA_V9):
        v3plus = receipt_schema in (_ACQUIRER.RECEIPT_SCHEMA_V3, _ACQUIRER.RECEIPT_SCHEMA_V4,
                                    _ACQUIRER.RECEIPT_SCHEMA_V5, _ACQUIRER.RECEIPT_SCHEMA_V6,
                                    _ACQUIRER.RECEIPT_SCHEMA_V7, _ACQUIRER.RECEIPT_SCHEMA_V8,
                                    _ACQUIRER.RECEIPT_SCHEMA_V9)
        v4 = receipt_schema in (_ACQUIRER.RECEIPT_SCHEMA_V4, _ACQUIRER.RECEIPT_SCHEMA_V5,
                                _ACQUIRER.RECEIPT_SCHEMA_V6, _ACQUIRER.RECEIPT_SCHEMA_V7,
                                _ACQUIRER.RECEIPT_SCHEMA_V8, _ACQUIRER.RECEIPT_SCHEMA_V9)
        v5 = receipt_schema in (_ACQUIRER.RECEIPT_SCHEMA_V5, _ACQUIRER.RECEIPT_SCHEMA_V6,
                                _ACQUIRER.RECEIPT_SCHEMA_V7, _ACQUIRER.RECEIPT_SCHEMA_V8,
                                _ACQUIRER.RECEIPT_SCHEMA_V9)
        v6 = receipt_schema in (_ACQUIRER.RECEIPT_SCHEMA_V6, _ACQUIRER.RECEIPT_SCHEMA_V7,
                                _ACQUIRER.RECEIPT_SCHEMA_V8, _ACQUIRER.RECEIPT_SCHEMA_V9)
        v7 = receipt_schema in (_ACQUIRER.RECEIPT_SCHEMA_V7, _ACQUIRER.RECEIPT_SCHEMA_V8,
                                _ACQUIRER.RECEIPT_SCHEMA_V9)
        v8 = receipt_schema in (_ACQUIRER.RECEIPT_SCHEMA_V8, _ACQUIRER.RECEIPT_SCHEMA_V9)
        omissions = receipt.get("omittedSymlinks" if v3plus else "omittedDanglingManSymlinks")
        omission_count = receipt.get("omittedSymlinkCount" if v3plus else "omittedDanglingManSymlinkCount")
        min_omissions = 0 if receipt_schema == _ACQUIRER.RECEIPT_SCHEMA_V9 else 1
        if (not isinstance(omissions, list) or not min_omissions <= len(omissions) <= _ACQUIRER.MAX_OMITTED_MAN_SYMLINKS or
                not isinstance(omission_count, int) or isinstance(omission_count, bool) or
                omission_count != len(omissions)):
            raise ValueError("system acquisition v2 omission list/count is malformed or inconsistent")
        if v8 and sum(1 for row in omissions if isinstance(row, dict) and
                      row.get("reason") == "locale-catalog-alias") > _ACQUIRER.MAX_OMITTED_LOCALE_CATALOGS:
            raise ValueError("locale catalog omission count exceeds its bound")
        package_pins = {(item["name"], item["version"], item["architecture"], item["fileName"], item["sha256"])
                        for item in manifest["packages"]}
        seen_omissions = set()
        previous_omission = ""
        omission_package_fields = {"name", "version", "architecture", "fileName", "archiveSha256"}
        for omission in omissions:
            omission_fields = {"path", "target", "package", "reason"} if v3plus else {"path", "target", "package"}
            if (not isinstance(omission, dict) or set(omission) != omission_fields or
                    not isinstance(omission.get("path"), str) or
                    not re.fullmatch(r"[A-Za-z0-9._+-]+(?:/[A-Za-z0-9._+-]+)*", omission["path"]) or
                    any(part in ("", ".", "..") for part in omission["path"].split("/")) or
                    (os.name == "nt" and "\\" in omission["path"]) or
                    not isinstance(omission.get("target"), str) or not omission["target"] or
                    len(omission["target"]) > 4096 or not isinstance(omission.get("package"), dict) or
                    set(omission["package"]) != omission_package_fields):
                raise ValueError("system acquisition omission entry is malformed or outside usr/share/man")
            path = omission["path"]
            reason = omission.get("reason", "dangling-target")
            if ((reason == "dangling-target" and not path.startswith("usr/share/man/")) or
                    (reason == "directory-alias" and not path.startswith("usr/share/doc/")) or
                    (reason == "unowned-system-config-alias" and
                     (not ((v4 and path == "etc/modules-load.d/modules.conf" and
                            omission["target"] == "../modules") or
                           (v7 and path == "usr/lib/environment.d/99-environment.conf" and
                            omission["target"] == "/etc/environment")) or
                      omission["package"].get("name") != "systemd")) or
                    (reason == "masked-device-alias" and
                     (not v5 or path not in _ACQUIRER.SYSTEMD_MASK_ALIASES or
                      omission["target"] != "/dev/null" or omission["package"].get("name") != "systemd")) or
                    (reason == "systemd-user-directory-alias" and
                     (not v6 or path != "etc/xdg/systemd/user" or omission["target"] != "../../systemd/user" or
                      omission["package"].get("name") != "systemd")) or
                    (reason == "locale-catalog-alias" and
                     (not v8 or re.fullmatch(r"usr/share/locale/(?:[a-z]{2}|(?:pt_BR|zh_CN|zh_TW))/LC_TIME/coreutils\.mo",
                                              path) is None or
                      omission["target"] != "../LC_MESSAGES/coreutils.mo" or
                      omission["package"].get("name") != "gnu-coreutils")) or
                    reason not in ("dangling-target", "directory-alias", "unowned-system-config-alias",
                                   "masked-device-alias", "systemd-user-directory-alias", "locale-catalog-alias") or
                    (not v3plus and reason != "dangling-target") or
                    (receipt_schema == _ACQUIRER.RECEIPT_SCHEMA_V3 and reason == "unowned-system-config-alias")):
                raise ValueError("system acquisition omission reason does not match its allowed path scope")
            if path in seen_omissions or (previous_omission and path.encode("utf-8") <= previous_omission.encode("utf-8")):
                raise ValueError("system acquisition omission paths are duplicated or unsorted")
            seen_omissions.add(path)
            previous_omission = path
            package = omission["package"]
            identity = (package["name"], package["version"], package["architecture"],
                        package["fileName"], package["archiveSha256"])
            if identity not in package_pins:
                raise ValueError("system acquisition omission is not bound to a manifest package")
            if reason == "masked-device-alias":
                omission_reasons[path] = reason
                continue
            try:
                normalized = _ACQUIRER.normalize_link_target(path, omission["target"])
                if not re.fullmatch(r"[A-Za-z0-9._+-]+(?:/[A-Za-z0-9._+-]+)*", normalized):
                    raise ValueError("omitted target is not a portable relative path")
                if reason == "locale-catalog-alias":
                    expected_target = path.rsplit("/", 2)[0] + "/LC_MESSAGES/coreutils.mo"
                    if normalized != expected_target:
                        raise ValueError("locale catalog omission target is not the exact locale sibling")
                normalized_targets[path] = normalized
                omission_reasons[path] = reason
            except ValueError as error:
                raise ValueError("system acquisition omission target is malformed or escapes root") from error

    rows = []
    total = 0
    root = acquired_root.resolve(strict=True)
    for current, directories, names in os.walk(root, followlinks=False):
        current_path = Path(current)
        for directory in directories:
            if (current_path / directory).is_symlink():
                raise ValueError("acquired system runtime contains a directory symlink")
        for name in names:
            path = current_path / name
            if path == receipt_path:
                continue
            entry = path.lstat()
            if not stat.S_ISREG(entry.st_mode):
                raise ValueError("acquired system runtime contains a non-regular file")
            relative = path.relative_to(root).as_posix()
            if relative.startswith("/") or any(part in ("", ".", "..") for part in relative.split("/")):
                raise ValueError("acquired system runtime contains an unsafe path")
            total += entry.st_size
            if entry.st_size > MAX_FILE_BYTES or total > MAX_TOTAL_BYTES:
                raise ValueError("acquired system runtime exceeds its byte bounds")
            rows.append({"path": relative, "bytes": entry.st_size, "sha256": sha256(path),
                         "executable": bool(entry.st_mode & 0o111)})
            if len(rows) > 30_000:
                raise ValueError("acquired system runtime exceeds its file bound")
    rows.sort(key=lambda row: row["path"].encode("utf-8"))
    tree_paths = {row["path"] for row in rows}
    def terminal_target(start: str) -> str:
        visited = set()
        current = start
        while current in normalized_targets:
            if current in visited:
                raise ValueError("system acquisition omission targets contain a symlink loop")
            visited.add(current)
            current = normalized_targets[current]
        return current

    for path in normalized_targets:
        if path in tree_paths:
            raise ValueError("system acquisition omission path exists in the acquired tree")
        candidate_path = root.joinpath(*path.split("/"))
        if candidate_path.exists() or candidate_path.is_symlink():
            raise ValueError("system acquisition omission path exists on disk")
        terminal = terminal_target(path)
        if omission_reasons[path] == "masked-device-alias":
            continue
        if terminal in tree_paths:
            raise ValueError("system acquisition omission resolves to a present file")
        candidate_target = root.joinpath(*terminal.split("/"))
        if omission_reasons[path] in ("directory-alias", "systemd-user-directory-alias"):
            if not candidate_target.is_dir() or candidate_target.is_symlink():
                raise ValueError("system acquisition directory alias does not resolve to an in-tree directory")
            if (omission_reasons[path] == "systemd-user-directory-alias" and
                    terminal != "etc/systemd/user"):
                raise ValueError("systemd user directory alias target is outside its exact package path")
        elif candidate_target.exists() or candidate_target.is_symlink():
            raise ValueError("system acquisition dangling omission resolves to a present target")
    canonical = json.dumps(rows, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
    tree_sha = hashlib.sha256(canonical).hexdigest()
    if (tree_sha != receipt["treeSha256"] or receipt.get("fileCount") != len(rows) or
            receipt.get("totalBytes") != total or
            sum(row["fileCount"] for row in packages) != len(rows) or
            sum(row["expandedBytes"] for row in packages) != total):
        raise ValueError("acquired system runtime tree does not match its receipt")
    if required_system_rows is not None:
        acquired_by_path = {row["path"]: row for row in rows}
        for relative, _source, size, digest, _executable in required_system_rows:
            raw_relative = (decode_portable_posix_path(relative)
                            if path_encoding == PATH_ENCODING else relative)
            acquired = acquired_by_path.get(raw_relative)
            if (acquired is None or acquired["bytes"] != size or
                    acquired["sha256"] != digest.lower()):
                raise ValueError(
                    "published system lock contains a file not covered by the verified package acquisition: " +
                    relative)
    if verified_inventory_out is not None:
        verified_inventory_out.clear()
        verified_inventory_out.extend(rows)
    return manifest, receipt, manifest_bytes, receipt_bytes


def reject_v4_symlink_inputs(system_lock_path: Path, manifest_path: Path):
    if system_lock_path.is_symlink():
        raise ValueError("v4 system lock input must not be a symlink")
    if manifest_path.is_symlink():
        raise ValueError("v4 system acquisition manifest must not be a symlink")


def component_rows(root: Path, lock_path: Path, kind: str, *, path_encoding: str | None = None):
    doc, lock_sha = load_json_with_sha(lock_path)
    if kind == "core":
        schema = doc.get("schema")
        if (schema not in ("circuitweave.csharp-hls-runtime-lock/v1",
                           "circuitweave.csharp-hls-runtime-lock/v2",
                           "circuitweave.csharp-hls-runtime-lock/v3",
                           "circuitweave.csharp-hls-runtime-lock/v4") or
                doc.get("rid") != "linux-x64" or doc.get("selfContained") is not True or
                not isinstance(doc.get("sourceHead"), str) or len(doc["sourceHead"]) != 40 or
                any(ch not in "0123456789abcdefABCDEF" for ch in doc["sourceHead"]) or
                not isinstance(doc.get("sourceSnapshotSha256"), str) or len(doc["sourceSnapshotSha256"]) != 64 or
                any(ch not in "0123456789abcdefABCDEF" for ch in doc["sourceSnapshotSha256"])):
            raise ValueError("Core producer lock schema or identity is unsupported")
        if schema in ("circuitweave.csharp-hls-runtime-lock/v2",
                      "circuitweave.csharp-hls-runtime-lock/v3",
                      "circuitweave.csharp-hls-runtime-lock/v4"):
            toolchain = doc.get("buildToolchain")
            expected_toolchain_fields = {"schema", "sdkVersion", "sdkTreeSha256", "sdkFileCount",
                                         "sdkTotalBytes", "sdkArchiveSha512Expected",
                                         "acquisitionManifestSha256Expected", "globalJsonSha256", "publishProfile"}
            if schema in ("circuitweave.csharp-hls-runtime-lock/v3",
                          "circuitweave.csharp-hls-runtime-lock/v4"):
                expected_toolchain_fields.add("captureAcquisition")
                capture_binding = toolchain.get("captureAcquisition") if isinstance(toolchain, dict) else None
                binding_fields = {"lockSha256", "receiptSha256", "manifestSha256", "treeSha256",
                                  "fileCount", "totalBytes"}
                if (not isinstance(capture_binding, dict) or set(capture_binding) != binding_fields or
                        any(not isinstance(capture_binding.get(field), str) or
                            not re.fullmatch(r"[0-9a-f]{64}", capture_binding[field])
                            for field in ("lockSha256", "receiptSha256", "manifestSha256", "treeSha256")) or
                        type(capture_binding.get("fileCount")) is not int or capture_binding["fileCount"] < 1 or
                        type(capture_binding.get("totalBytes")) is not int or capture_binding["totalBytes"] < 1):
                    raise ValueError("Core producer capture-acquisition binding is malformed")
            if (not isinstance(toolchain, dict) or set(toolchain) != expected_toolchain_fields or
                    toolchain.get("schema") != ("circuitweave.csharp-hls-build-toolchain/v2"
                        if schema in ("circuitweave.csharp-hls-runtime-lock/v3",
                                      "circuitweave.csharp-hls-runtime-lock/v4")
                        else "circuitweave.csharp-hls-build-toolchain/v1") or
                    toolchain.get("sdkVersion") != "11.0.100" or
                    not isinstance(toolchain.get("sdkTreeSha256"), str) or len(toolchain["sdkTreeSha256"]) != 64 or
                    any(ch not in "0123456789abcdef" for ch in toolchain["sdkTreeSha256"]) or
                    not isinstance(toolchain.get("sdkFileCount"), int) or isinstance(toolchain["sdkFileCount"], bool) or
                    not 1 <= toolchain["sdkFileCount"] <= 30_000 or
                    not isinstance(toolchain.get("sdkTotalBytes"), int) or isinstance(toolchain["sdkTotalBytes"], bool) or
                    not 0 < toolchain["sdkTotalBytes"] <= 4 * 1024 * 1024 * 1024 or
                    toolchain.get("sdkArchiveSha512Expected") !=
                    "1bec9cca2ec689b1e80245b84f2b53c9441d1aa6daccf2ceb27490768bffa95954fa585bd275def31069d874d543d9ba9e6591fe9ade2dbd9f34ec5c0fd0050c" or
                    toolchain.get("acquisitionManifestSha256Expected") !=
                    hashlib.sha256((Path(__file__).resolve().parent / "pins" /
                                    "csharp-hls-capture-runtime-inputs.v1.json").read_bytes()).hexdigest() or
                    not isinstance(toolchain.get("globalJsonSha256"), str) or len(toolchain["globalJsonSha256"]) != 64 or
                    any(ch not in "0123456789abcdef" for ch in toolchain["globalJsonSha256"]) or
                    toolchain.get("publishProfile") != "release-linux-x64-self-contained-v1"):
                raise ValueError("Core producer build-toolchain metadata is unsupported or tampered")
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
    core_image_rows = []
    seen = set()
    previous = ""
    for row in rows:
        if kind == "system":
            relative, size = row.get("path"), row.get("length")
        else:
            relative, size = row.get("path"), row.get("bytes")
        digest = row.get("sha256")
        if not isinstance(relative, str):
            raise ValueError(f"invalid or duplicate {kind} lock entry")
        if path_encoding == PATH_ENCODING:
            raw_relative = (decode_portable_posix_path(relative) if kind == "system" else relative)
            output_relative = (relative if kind == "system" else encode_portable_posix_path(relative))
        else:
            raw_relative = relative
            output_relative = relative
        if (not raw_relative or raw_relative.startswith("/") or
                (path_encoding != PATH_ENCODING and "\\" in raw_relative) or
                any(part in ("", ".", "..") for part in raw_relative.split("/")) or
                "\0" in raw_relative or
                not isinstance(size, int) or isinstance(size, bool) or size < 0 or size > MAX_FILE_BYTES or
                not isinstance(digest, str) or len(digest) != 64 or
                any(ch not in "0123456789abcdefABCDEF" for ch in digest) or output_relative in seen):
            raise ValueError(f"invalid or duplicate {kind} lock entry")
        if previous and output_relative <= previous:
            raise ValueError(f"{kind} component lock entries are not ordered by portable path")
        previous = output_relative
        seen.add(output_relative)
        source = root.joinpath(*raw_relative.split("/"))
        info = source.lstat()
        if not stat.S_ISREG(info.st_mode) or info.st_size != size or sha256(source) != digest.lower():
            raise ValueError(f"stale or non-regular {kind} input: {raw_relative}")
        if kind == "capture":
            executable = row.get("executable")
            if not isinstance(executable, bool):
                raise ValueError("capture SDK executable marker is malformed")
        elif kind == "core":
            executable = False
            core_image_rows.append((raw_relative, source, size, digest.lower(), executable))
        else:
            executable = False
        mapped.append((output_relative, source, size, digest.lower(), executable))
    if kind == "core" and doc.get("schema") == "circuitweave.csharp-hls-runtime-lock/v4":
        expected_image = doc.get("producerImageSha256")
        source_snapshot = doc["sourceSnapshotSha256"]
        if (not isinstance(expected_image, str) or not re.fullmatch(r"[0-9a-f]{64}", expected_image) or
                producer_image_sha256(core_image_rows, source_snapshot) != expected_image):
            raise ValueError("Core producer image SHA-256 does not match the v4 locked file closure")
    return mapped, doc.get("sourceSnapshotSha256") if kind == "core" else None, lock_sha, doc


def producer_image_sha256(core_rows, source_snapshot: str) -> str:
    if not any(row[0] == "CircuitWeave.Cli" for row in core_rows):
        raise ValueError("Core producer lock is missing the CircuitWeave.Cli apphost")
    inventory = "\n".join(relative + "\t" + str(size) + "\t" + digest
                          for relative, _source, size, digest, _executable in sorted(core_rows, key=lambda row: row[0]))
    payload = ("circuitweave-csharp-hls-producer-image/v1\n" + source_snapshot.upper() + "\n" + inventory + "\n")
    return hashlib.sha256(payload.encode("utf-8")).hexdigest()


def verify_core_capture_binding(core_doc: dict, capture_doc: dict, capture_lock_sha: str,
                                capture_rows: list[tuple[str, Path, int, str, bool]]) -> None:
    """Cross-check Core v3/v4 build SDK acquisition pins against exact captured runtime rows."""
    if core_doc.get("schema") not in ("circuitweave.csharp-hls-runtime-lock/v3",
                                       "circuitweave.csharp-hls-runtime-lock/v4"):
        return
    toolchain = core_doc["buildToolchain"]
    binding = toolchain["captureAcquisition"]
    acquisition = capture_doc["acquisition"]
    if (binding["lockSha256"] != capture_lock_sha or
            binding["receiptSha256"] != acquisition["receiptSha256"] or
            binding["manifestSha256"] != acquisition["manifestSha256"] or
            binding["treeSha256"] != acquisition["treeSha256"] or
            binding["fileCount"] != capture_doc["fileCount"] or
            binding["totalBytes"] != capture_doc["totalBytes"]):
        raise ValueError("Core build capture-acquisition binding disagrees with the composed capture component")
    tree_rows = [{"path": relative, "bytes": size, "sha256": digest, "executable": executable}
                 for relative, _source, size, digest, executable in capture_rows]
    tree_rows.sort(key=lambda row: row["path"].encode("utf-8"))
    tree_sha = hashlib.sha256(json.dumps(tree_rows, ensure_ascii=False,
        separators=(",", ":")).encode("utf-8")).hexdigest()
    if (tree_sha != acquisition["treeSha256"] or len(tree_rows) != acquisition["fileCount"] or
            sum(row["bytes"] for row in tree_rows) != acquisition["totalBytes"]):
        raise ValueError("capture runtime rows do not match the acquisition tree")
    sdk_prefix = "sdk/11.0.100/"
    sdk_rows = [{"path": relative[len(sdk_prefix):], "kind": "file", "bytes": size,
                 "sha256": digest, "executable": executable}
                for relative, _source, size, digest, executable in capture_rows
                if relative.startswith(sdk_prefix)]
    sdk_rows.sort(key=lambda row: row["path"].encode("utf-8"))
    sdk_sha = hashlib.sha256(b"circuitweave-csharp-hls-sdk-tree/v1\n" +
        json.dumps(sdk_rows, ensure_ascii=False, separators=(",", ":")).encode("utf-8")).hexdigest()
    if (sdk_sha != toolchain["sdkTreeSha256"] or len(sdk_rows) != toolchain["sdkFileCount"] or
            sum(row["bytes"] for row in sdk_rows) != toolchain["sdkTotalBytes"]):
        raise ValueError("Core build SDK subtree differs from the composed capture SDK")


def python_closure_sha256(rows, *, path_encoding: str | None = None) -> str:
    path_rows = [(encode_portable_posix_path(relative) if path_encoding == PATH_ENCODING else relative,
                  size, digest)
                 for relative, _source, size, digest, _executable in rows]
    path_rows.sort(key=lambda row: row[0].encode("utf-8"))
    inventory = [{"path": relative, "bytes": size, "sha256": digest}
                 for relative, size, digest in path_rows]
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


def verify_python_package_coverage(python_runtime_rows, package_rows):
    """Require the locked Python closure to be byte-identical to signed package inputs."""
    acquired_by_path = {row["path"]: row for row in package_rows}
    for relative, _source, size, digest, _executable in python_runtime_rows:
        acquired = acquired_by_path.get(relative)
        if (acquired is None or acquired["bytes"] != size or
                acquired["sha256"] != digest.lower()):
            raise ValueError(
                "Python runtime file is not covered by the verified package acquisition: " + relative)


def verify_python_route_mode_policy(python_runtime_rows):
    """The route runs only its interpreter; stdlib sources are data, not executables."""
    paths = {relative for relative, _source, _size, _digest, _executable in python_runtime_rows}
    if "usr/bin/python3" not in paths:
        raise ValueError("Python runtime is missing its executable usr/bin/python3 interpreter")
    for relative, _source, _size, _digest, executable in python_runtime_rows:
        expected = relative == "usr/bin/python3"
        if bool(executable) != expected or bool(executable or relative in EXECUTABLES) != expected:
            raise ValueError("Python runtime route executable mode is invalid: " + relative)


def copy_locked(stage: Path, mapped_rows, *, path_encoding: str | None = None,
                max_files: int = MAX_FILES):
    files = {}
    total = 0
    for relative, source, expected_size, expected_sha, executable in mapped_rows:
        materialized_relative = (decode_portable_posix_path(relative)
                                 if path_encoding == PATH_ENCODING else relative)
        path = Path(materialized_relative)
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
        if len(files) > max_files or copied > MAX_FILE_BYTES or total > MAX_TOTAL_BYTES:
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
    parser.add_argument("--system-acquisition-manifest", type=Path)
    parser.add_argument("--system-acquired-runtime", type=Path)
    parser.add_argument("--system-source-evidence", type=Path)
    parser.add_argument("--cgroup-helper-runtime", type=Path)
    parser.add_argument("--cgroup-helper-lock-sha256")
    parser.add_argument("--python-runtime", type=Path, required=True,
                        help="locked at composition time; root contains usr/bin/python3 and its stdlib")
    parser.add_argument("--bundle-dir", type=Path, required=True)
    parser.add_argument("--staging-parent", type=Path,
                        help="short existing same-volume directory used to avoid Windows MAX_PATH during composition")
    args = parser.parse_args()
    try:
        if (args.cgroup_helper_runtime is None) != (args.cgroup_helper_lock_sha256 is None):
            raise ValueError("--cgroup-helper-runtime and --cgroup-helper-lock-sha256 must be supplied together")
        if args.cgroup_helper_runtime is not None:
            if (args.system_acquisition_manifest is None or args.system_acquired_runtime is None or
                    args.system_source_evidence is None):
                raise ValueError("route v9 cgroup helper requires source-verified system acquisition inputs")
            if not re.fullmatch(r"[0-9a-f]{64}", args.cgroup_helper_lock_sha256):
                raise ValueError("cgroup helper external lock SHA-256 is malformed")
        if (args.system_acquisition_manifest is None) != (args.system_acquired_runtime is None):
            raise ValueError("--system-acquisition-manifest and --system-acquired-runtime must be supplied together")
        if args.system_acquisition_manifest is None and args.system_source_evidence is not None:
            raise ValueError("--system-source-evidence requires system acquisition provenance")
        if args.system_acquisition_manifest is not None:
            reject_v4_symlink_inputs(args.system_lock, args.system_acquisition_manifest)
            if args.system_source_evidence is not None and args.system_source_evidence.is_symlink():
                raise ValueError("system source evidence must not be a symlink")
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
        helper_root = None
        if args.cgroup_helper_runtime is not None:
            if args.cgroup_helper_runtime.is_symlink():
                raise ValueError("cgroup helper runtime root must not be a symlink")
            helper_root = args.cgroup_helper_runtime.resolve(strict=True)
            if not helper_root.is_dir() or any(helper_root == runtime or helper_root in runtime.parents or
                    runtime in helper_root.parents for runtime in roots):
                raise ValueError("cgroup helper runtime must be a separate real directory")
            if destination == helper_root or destination in helper_root.parents or helper_root in destination.parents:
                raise ValueError("bundle destination must be separate from the cgroup helper runtime")
        acquired_root = None
        manifest_path = None
        source_evidence_path = None
        if args.system_acquisition_manifest is not None:
            acquired_root_input = args.system_acquired_runtime
            if acquired_root_input.is_symlink():
                raise ValueError("acquired system runtime root must not be a symlink")
            acquired_root = acquired_root_input.resolve(strict=True)
            if not acquired_root.is_dir() or any(acquired_root == root or root in acquired_root.parents or
                    root in acquired_root.parents for root in roots[:2] + roots[3:]):
                raise ValueError("acquired system runtime must be a separate real directory")
            manifest_path = args.system_acquisition_manifest.resolve(strict=True)
            source_evidence_path = (args.system_source_evidence.resolve(strict=True)
                                    if args.system_source_evidence is not None else None)
            if source_evidence_path is not None and (
                    source_evidence_path == acquired_root or acquired_root in source_evidence_path.parents or
                    any(source_evidence_path == runtime or source_evidence_path in runtime.parents
                        for runtime in roots)):
                raise ValueError("system source evidence must be a separate input file outside runtime trees")
            if helper_root is not None and (helper_root == acquired_root or helper_root in acquired_root.parents or
                    acquired_root in helper_root.parents or helper_root == manifest_path or
                    helper_root in manifest_path.parents or
                    (source_evidence_path is not None and (helper_root == source_evidence_path or
                        helper_root in source_evidence_path.parents))):
                raise ValueError("cgroup helper runtime must be separate from system acquisition inputs")
        core_lock_probe, _ = load_json_with_sha(args.core_lock.resolve(strict=True))
        path_encoding = (PATH_ENCODING if (args.system_acquisition_manifest is not None and
                                           source_evidence_path is not None) or
                                           core_lock_probe.get("schema") in ("circuitweave.csharp-hls-runtime-lock/v3",
                                                                               "circuitweave.csharp-hls-runtime-lock/v4") else None)
        core_rows, source_snapshot, core_lock_sha, core_doc = component_rows(
            roots[0], args.core_lock.resolve(strict=True), "core", path_encoding=path_encoding)
        if not isinstance(source_snapshot, str) or len(source_snapshot) != 64 or any(
                ch not in "0123456789abcdefABCDEF" for ch in source_snapshot):
            raise ValueError("Core source snapshot SHA-256 is malformed")
        capture_rows, _, capture_lock_sha, capture_doc = component_rows(
            roots[1], args.capture_lock.resolve(strict=True), "capture", path_encoding=path_encoding)
        system_rows, _, system_lock_sha, _system_doc = component_rows(
            roots[2], args.system_lock.resolve(strict=True), "system", path_encoding=path_encoding)
        if helper_root is not None:
            if path_encoding != PATH_ENCODING or core_lock_probe.get("schema") not in (
                    "circuitweave.csharp-hls-runtime-lock/v3", "circuitweave.csharp-hls-runtime-lock/v4"):
                raise ValueError("route v9 requires pathEncoding and Core runtime lock v3/v4 capture linkage")
            if any(row[0] == "usr/bin/cw-cgroup-dir" for row in system_rows):
                raise ValueError("system runtime must exclude source-built usr/bin/cw-cgroup-dir")
            helper_component, helper_rows = verify_cgroup_helper_bundle(
                helper_root, args.cgroup_helper_lock_sha256, CGROUP_HELPER_PIN_PATH)
        else:
            helper_component, helper_rows = None, []
        system_acquisition = None
        system_package_inventory_bytes = None
        if args.system_acquisition_manifest is not None:
            assert acquired_root is not None and manifest_path is not None
            acquired_inventory = []
            manifest, receipt, manifest_bytes, receipt_bytes = verify_system_acquisition(
                manifest_path, acquired_root, source_evidence_path, system_rows, acquired_inventory,
                path_encoding=path_encoding)
            system_acquisition = {
                "lockSha256": system_lock_sha,
                "lockPath": SYSTEM_LOCK_PATH,
                "manifestSha256": hashlib.sha256(manifest_bytes).hexdigest(),
                "manifestPath": SYSTEM_MANIFEST_PATH,
                "receiptSha256": hashlib.sha256(receipt_bytes).hexdigest(),
                "receiptPath": SYSTEM_RECEIPT_PATH,
                "treeSha256": receipt["treeSha256"],
                "distribution": manifest["distribution"],
                "release": manifest["release"],
                "architecture": manifest["architecture"],
            }
            if source_evidence_path is not None:
                inventory_doc = {
                    "schema": SYSTEM_PACKAGE_FILE_INVENTORY_SCHEMA,
                    "distribution": manifest["distribution"],
                    "release": manifest["release"],
                    "architecture": manifest["architecture"],
                    "files": acquired_inventory,
                }
                system_package_inventory_bytes = json.dumps(
                    inventory_doc, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
                if len(system_package_inventory_bytes) > MAX_LOCK_BYTES:
                    raise ValueError("system package-file inventory exceeds the 8 MiB route evidence bound")
                system_acquisition.update({
                    "sourceEvidenceSha256": receipt["sourceEvidenceSha256"],
                    "sourceEvidencePath": SYSTEM_SOURCE_EVIDENCE_PATH,
                    "sourceSnapshotSha256": receipt["sourceSnapshotSha256"],
                    "repositorySignerFingerprint": receipt["repositorySignerFingerprint"],
                    "packageFileInventoryPath": SYSTEM_PACKAGE_FILE_INVENTORY_PATH,
                    "packageFileInventorySha256": hashlib.sha256(system_package_inventory_bytes).hexdigest(),
                })
        py_rows = python_rows(roots[3])
        if system_acquisition is not None and "sourceEvidenceSha256" in system_acquisition:
            verify_python_route_mode_policy(py_rows)
            verify_python_package_coverage(py_rows, acquired_inventory)
        mapped = [("core/" + rel, src, size, digest, executable) for rel, src, size, digest, executable in core_rows]
        mapped += [("capture/dotnet/" + rel, src, size, digest, executable) for rel, src, size, digest, executable in capture_rows]
        mapped += [(rel, src, size, digest, executable) for rel, src, size, digest, executable in system_rows]
        mapped += helper_rows
        if system_acquisition is not None:
            system_lock_path = args.system_lock.resolve(strict=True)
            manifest_path = args.system_acquisition_manifest.resolve(strict=True)
            receipt_path = args.system_acquired_runtime.resolve(strict=True) / _ACQUIRER.RECEIPT_FILENAME
            for destination_path, source_path, expected_sha in (
                    (SYSTEM_LOCK_PATH, system_lock_path, system_acquisition["lockSha256"]),
                    (SYSTEM_MANIFEST_PATH, manifest_path, system_acquisition["manifestSha256"]),
                    (SYSTEM_RECEIPT_PATH, receipt_path, system_acquisition["receiptSha256"])):
                size = source_path.stat().st_size
                if size > MAX_FILE_BYTES:
                    raise ValueError("system provenance artifact exceeds the composed-file byte bound")
                mapped.append((destination_path, source_path, size, expected_sha, False))
            if "sourceEvidenceSha256" in system_acquisition:
                source_info = source_evidence_path.lstat()
                if not stat.S_ISREG(source_info.st_mode) or source_info.st_size > MAX_FILE_BYTES:
                    raise ValueError("system source evidence exceeds the composed-file byte bound")
                mapped.append((SYSTEM_SOURCE_EVIDENCE_PATH, source_evidence_path, source_info.st_size,
                               system_acquisition["sourceEvidenceSha256"], False))
        mapped += [(rel, src, size, digest, executable) for rel, src, size, digest, executable in py_rows]
        source_head = core_doc["sourceHead"].lower()
        producer_image = producer_image_sha256(core_rows, source_snapshot)
        acquisition = capture_doc["acquisition"]
        verify_core_capture_binding(core_doc, capture_doc, capture_lock_sha, capture_rows)
        core_component = {"lockSha256": core_lock_sha, "sourceHead": source_head,
                          "sourceSnapshotSha256": source_snapshot.lower()}
        core_lock_schema = core_doc.get("schema")
        if system_acquisition is not None and core_lock_schema not in (
                "circuitweave.csharp-hls-runtime-lock/v2", "circuitweave.csharp-hls-runtime-lock/v3",
                "circuitweave.csharp-hls-runtime-lock/v4"):
            raise ValueError("generator-route lock v4 requires Core runtime lock v2 build-toolchain provenance")
        if core_lock_schema in ("circuitweave.csharp-hls-runtime-lock/v2",
                                "circuitweave.csharp-hls-runtime-lock/v3",
                                "circuitweave.csharp-hls-runtime-lock/v4"):
            core_component["buildToolchain"] = core_doc["buildToolchain"]
        if core_lock_schema in ("circuitweave.csharp-hls-runtime-lock/v3",
                                "circuitweave.csharp-hls-runtime-lock/v4"):
            capture_binding = core_doc["buildToolchain"]["captureAcquisition"]
            if (capture_binding["lockSha256"] != capture_lock_sha or
                    capture_binding["receiptSha256"] != acquisition["receiptSha256"] or
                    capture_binding["manifestSha256"] != acquisition["manifestSha256"] or
                    capture_binding["treeSha256"] != acquisition["treeSha256"] or
                    capture_binding["fileCount"] != capture_doc["fileCount"] or
                    capture_binding["totalBytes"] != capture_doc["totalBytes"]):
                raise ValueError("Core build capture-acquisition binding disagrees with the composed capture component")
        component_pins = {
            "core": core_component,
            "capture": {"lockSha256": capture_lock_sha, "sdkVersion": capture_doc["sdkVersion"],
                        "acquisitionReceiptSha256": acquisition["receiptSha256"],
                        "manifestSha256": acquisition["manifestSha256"],
                        "treeSha256": acquisition["treeSha256"],
                        **({"fileCount": capture_doc["fileCount"], "totalBytes": capture_doc["totalBytes"]}
                           if core_lock_schema in ("circuitweave.csharp-hls-runtime-lock/v3",
                                                   "circuitweave.csharp-hls-runtime-lock/v4") else {})},
            "system": system_acquisition if system_acquisition is not None else {"lockSha256": system_lock_sha},
            "python": {"closureSha256": python_closure_sha256(py_rows, path_encoding=path_encoding),
                       "filePaths": sorted(
                           (encode_portable_posix_path(row[0]) if path_encoding == PATH_ENCODING else row[0]
                            for row in py_rows), key=lambda path: path.encode("utf-8"))},
        }
        if helper_component is not None:
            component_pins["cgroupHelper"] = helper_component
        with tempfile.TemporaryDirectory(prefix="cwhls-", dir=staging_parent) as temporary:
            bundle_stage = Path(temporary) / "bundle"
            runtime_stage = bundle_stage / "runtime"
            runtime_stage.mkdir(parents=True)
            if system_package_inventory_bytes is not None:
                inventory_source = Path(temporary) / "system-package-file-inventory.json"
                inventory_source.write_bytes(system_package_inventory_bytes)
                mapped.append((SYSTEM_PACKAGE_FILE_INVENTORY_PATH, inventory_source,
                               len(system_package_inventory_bytes),
                               system_acquisition["packageFileInventorySha256"], False))
            files, total = copy_locked(runtime_stage, mapped, path_encoding=path_encoding,
                                       max_files=MAX_FILES_V7 if path_encoding == PATH_ENCODING else MAX_FILES)
            entries = sorted(files.values(), key=lambda row: row["path"].encode("utf-8"))
            route_schema = (SCHEMA_V9 if helper_component is not None else
                            SCHEMA_V8 if core_lock_schema in ("circuitweave.csharp-hls-runtime-lock/v3",
                                                               "circuitweave.csharp-hls-runtime-lock/v4") else
                            SCHEMA_V7 if path_encoding == PATH_ENCODING else
                            SCHEMA_V6 if system_acquisition is not None and
                            "packageFileInventorySha256" in system_acquisition else
                            SCHEMA_V5 if system_acquisition is not None and
                            "sourceEvidenceSha256" in system_acquisition else
                            SCHEMA_V4 if system_acquisition is not None else
                            SCHEMA_V3 if core_lock_schema == "circuitweave.csharp-hls-runtime-lock/v2" else SCHEMA_V2)
            lock = {"schema": route_schema, "runtime": "csharp-hls-generator-route-runtime", "rid": "linux-x64",
                    "sourceHead": source_head, "sourceSnapshotSha256": source_snapshot.lower(),
                    "producerImageSha256": producer_image, "components": component_pins,
                    "fileCount": len(entries),
                    "totalBytes": total, "files": entries}
            if route_schema in (SCHEMA_V7, SCHEMA_V8, SCHEMA_V9) and path_encoding == PATH_ENCODING:
                lock["pathEncoding"] = PATH_ENCODING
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
    except (OSError, ValueError, KeyError, TypeError, json.JSONDecodeError, subprocess.SubprocessError) as error:
        print(json.dumps({"status": "Refused", "code": "CWHLS4003", "message": str(error)},
                         separators=(",", ":")), file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
