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
SYSTEM_LOCK_PATH = "provenance/system-runtime/system-lock.json"
SYSTEM_MANIFEST_PATH = "provenance/system-runtime/inputs.v1.json"
SYSTEM_RECEIPT_PATH = "provenance/system-runtime/acquisition-receipt.json"
SYSTEM_SOURCE_EVIDENCE_PATH = "provenance/system-runtime/source-evidence.tar.gz"
SYSTEM_PACKAGE_FILE_INVENTORY_PATH = "provenance/system-runtime/package-file-inventory.v1.json"
SYSTEM_PACKAGE_FILE_INVENTORY_SCHEMA = "circuitweave.csharp-hls-route-system-runtime-file-inventory/v1"
_ACQUIRER_PATH = Path(__file__).with_name("acquire-csharp-hls-route-system-runtime.py")
_ACQUIRER_SPEC = importlib.util.spec_from_file_location("cwhls_route_system_acquirer", _ACQUIRER_PATH)
_ACQUIRER = importlib.util.module_from_spec(_ACQUIRER_SPEC)
_ACQUIRER_SPEC.loader.exec_module(_ACQUIRER)
_SOURCE_VERIFIER_PATH = Path(__file__).with_name("verify-csharp-hls-route-system-runtime-source.py")
_SOURCE_VERIFIER_SPEC = importlib.util.spec_from_file_location("cwhls_route_system_source_verifier", _SOURCE_VERIFIER_PATH)
_SOURCE_VERIFIER = importlib.util.module_from_spec(_SOURCE_VERIFIER_SPEC)
_SOURCE_VERIFIER_SPEC.loader.exec_module(_SOURCE_VERIFIER)
MAX_FILES = 10_000
MAX_FILE_BYTES = 512 * 1024 * 1024
MAX_TOTAL_BYTES = 8 * 1024 * 1024 * 1024
MAX_LOCK_BYTES = 8 * 1024 * 1024
EXECUTABLES = {
    "usr/bin/python3", "capture/dotnet/dotnet", "usr/bin/bwrap",
    "usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2", "usr/bin/dash", "usr/bin/cw-cgroup-dir",
    "usr/bin/systemctl", "core/CircuitWeave.Cli",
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


def verify_system_acquisition(manifest_path: Path, acquired_root: Path,
                              source_evidence_path: Path | None = None,
                              required_system_rows: list[tuple] | None = None,
                              verified_inventory_out: list[dict] | None = None):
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
            acquired = acquired_by_path.get(relative)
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


def component_rows(root: Path, lock_path: Path, kind: str):
    doc, lock_sha = load_json_with_sha(lock_path)
    if kind == "core":
        schema = doc.get("schema")
        if (schema not in ("circuitweave.csharp-hls-runtime-lock/v1",
                           "circuitweave.csharp-hls-runtime-lock/v2") or
                doc.get("rid") != "linux-x64" or doc.get("selfContained") is not True or
                not isinstance(doc.get("sourceHead"), str) or len(doc["sourceHead"]) != 40 or
                any(ch not in "0123456789abcdefABCDEF" for ch in doc["sourceHead"]) or
                not isinstance(doc.get("sourceSnapshotSha256"), str) or len(doc["sourceSnapshotSha256"]) != 64 or
                any(ch not in "0123456789abcdefABCDEF" for ch in doc["sourceSnapshotSha256"])):
            raise ValueError("Core producer lock schema or identity is unsupported")
        if schema == "circuitweave.csharp-hls-runtime-lock/v2":
            toolchain = doc.get("buildToolchain")
            expected_toolchain_fields = {"schema", "sdkVersion", "sdkTreeSha256", "sdkFileCount",
                                         "sdkTotalBytes", "sdkArchiveSha512Expected",
                                         "acquisitionManifestSha256Expected", "globalJsonSha256", "publishProfile"}
            if (not isinstance(toolchain, dict) or set(toolchain) != expected_toolchain_fields or
                    toolchain.get("schema") != "circuitweave.csharp-hls-build-toolchain/v1" or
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
    parser.add_argument("--system-acquisition-manifest", type=Path)
    parser.add_argument("--system-acquired-runtime", type=Path)
    parser.add_argument("--system-source-evidence", type=Path)
    parser.add_argument("--python-runtime", type=Path, required=True,
                        help="locked at composition time; root contains usr/bin/python3 and its stdlib")
    parser.add_argument("--bundle-dir", type=Path, required=True)
    parser.add_argument("--staging-parent", type=Path,
                        help="short existing same-volume directory used to avoid Windows MAX_PATH during composition")
    args = parser.parse_args()
    try:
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
        core_rows, source_snapshot, core_lock_sha, core_doc = component_rows(
            roots[0], args.core_lock.resolve(strict=True), "core")
        if not isinstance(source_snapshot, str) or len(source_snapshot) != 64 or any(
                ch not in "0123456789abcdefABCDEF" for ch in source_snapshot):
            raise ValueError("Core source snapshot SHA-256 is malformed")
        capture_rows, _, capture_lock_sha, capture_doc = component_rows(
            roots[1], args.capture_lock.resolve(strict=True), "capture")
        system_rows, _, system_lock_sha, _system_doc = component_rows(
            roots[2], args.system_lock.resolve(strict=True), "system")
        system_acquisition = None
        system_package_inventory_bytes = None
        if args.system_acquisition_manifest is not None:
            acquired_root_input = args.system_acquired_runtime
            if acquired_root_input.is_symlink():
                raise ValueError("acquired system runtime root must not be a symlink")
            acquired_root = acquired_root_input.resolve(strict=True)
            if not acquired_root.is_dir() or any(acquired_root == root or acquired_root in root.parents or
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
            acquired_inventory = []
            manifest, receipt, manifest_bytes, receipt_bytes = verify_system_acquisition(
                manifest_path, acquired_root, source_evidence_path, system_rows, acquired_inventory)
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
        mapped = [("core/" + rel, src, size, digest, executable) for rel, src, size, digest, executable in core_rows]
        mapped += [("capture/dotnet/" + rel, src, size, digest, executable) for rel, src, size, digest, executable in capture_rows]
        mapped += [(rel, src, size, digest, executable) for rel, src, size, digest, executable in system_rows]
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
        core_component = {"lockSha256": core_lock_sha, "sourceHead": source_head,
                          "sourceSnapshotSha256": source_snapshot.lower()}
        core_lock_schema = core_doc.get("schema")
        if system_acquisition is not None and core_lock_schema != "circuitweave.csharp-hls-runtime-lock/v2":
            raise ValueError("generator-route lock v4 requires Core runtime lock v2 build-toolchain provenance")
        if core_lock_schema == "circuitweave.csharp-hls-runtime-lock/v2":
            core_component["buildToolchain"] = core_doc["buildToolchain"]
        component_pins = {
            "core": core_component,
            "capture": {"lockSha256": capture_lock_sha, "sdkVersion": capture_doc["sdkVersion"],
                        "acquisitionReceiptSha256": acquisition["receiptSha256"],
                        "manifestSha256": acquisition["manifestSha256"],
                        "treeSha256": acquisition["treeSha256"]},
            "system": system_acquisition if system_acquisition is not None else {"lockSha256": system_lock_sha},
            "python": {"closureSha256": python_closure_sha256(py_rows),
                       "filePaths": [row[0] for row in sorted(py_rows, key=lambda row: row[0])]},
        }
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
            files, total = copy_locked(runtime_stage, mapped)
            entries = sorted(files.values(), key=lambda row: row["path"].encode("utf-8"))
            route_schema = (SCHEMA_V6 if system_acquisition is not None and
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
