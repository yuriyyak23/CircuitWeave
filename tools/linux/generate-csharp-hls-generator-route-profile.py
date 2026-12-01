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
LOCK_SCHEMA_V7 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v7"
LOCK_SCHEMA_V8 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v8"
LOCK_SCHEMA_V9 = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v9"
PROFILE_SCHEMA_V1 = "circuitweave.studio.csharp-hls-generator-route-profile/v1"
PROFILE_SCHEMA_V2 = "circuitweave.studio.csharp-hls-generator-route-profile/v2"
PROFILE_SCHEMA_V3 = "circuitweave.studio.csharp-hls-generator-route-profile/v3"
HOST_PINS_SCHEMA_V1 = "circuitweave.csharp-hls-generator-host-pins/v1"
SHA = re.compile(r"\A[0-9a-fA-F]{64}\Z")
WINDOWS_ABSOLUTE_PATH = re.compile(r"\A[A-Za-z]:\\(?:[^<>:\"/\\|?*\x00-\x1f]+\\?)*\Z")
ENCODED_RELATIVE = re.compile(r"\A(?:[A-Za-z0-9._+-]|%[0-9A-F]{2})+(?:/(?:[A-Za-z0-9._+-]|%[0-9A-F]{2})+)*\Z")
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


def compute_host_component_pins(runtime: Path, host_root: Path = Path("/")) -> dict[str, str]:
    """Recompute v1 pins exactly as the Core Linux sandbox host does."""
    core = runtime / "core"
    capture_runtime = runtime / "capture/dotnet"
    digest_value = hashlib.sha256()
    _append_tree_entries(digest_value, core)
    bwrap = runtime / "usr/bin/bwrap"
    if bwrap.is_symlink() or not bwrap.is_file():
        raise ValueError("route bundle bwrap is absent or linked")
    _append_entry(digest_value, "bwrap/" + bwrap.name, bwrap.read_bytes())
    # Hash the actual host's loader/library tree and fixed helpers. The composed route carries
    # their acquisition evidence, but those bytes are not substituted for the host files that
    # the sandbox process will execute or load outside bubblewrap.
    host_root = host_root.resolve(strict=True)
    library_root = host_root / "usr/lib/x86_64-linux-gnu"
    _append_tree_entries(digest_value, library_root)
    for name in HOST_HELPERS:
        path = host_root / ("usr/lib/x86_64-linux-gnu/" + name if name == "ld-linux-x86-64.so.2" else "usr/bin/" + name)
        if not path.is_file():
            raise ValueError(f"qualified host helper is absent: {path}")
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
        is_link = stat.S_ISLNK(info.st_mode)
        # File.GetUnixFileMode follows links on the Core side. Keep the link target text
        # in the entry, but hash the target's permission bits to match that API.
        mode = stat.S_IMODE(path.stat().st_mode) if is_link else stat.S_IMODE(info.st_mode)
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


def _validate_v8_capture_binding(lock: dict, rows: list[dict]) -> None:
    components = lock["components"]
    core, capture, system = components["core"], components["capture"], components["system"]
    toolchain = core.get("buildToolchain") if isinstance(core, dict) else None
    binding = toolchain.get("captureAcquisition") if isinstance(toolchain, dict) else None
    binding_fields = {"lockSha256", "receiptSha256", "manifestSha256", "treeSha256", "fileCount", "totalBytes"}
    if not isinstance(binding, dict) or set(binding) != binding_fields or any(
            not isinstance(binding.get(name), str) or not SHA.fullmatch(binding[name])
            for name in ("lockSha256", "receiptSha256", "manifestSha256", "treeSha256")) or \
            type(binding.get("fileCount")) is not int or not 1 <= binding["fileCount"] <= 20_000 or \
            type(binding.get("totalBytes")) is not int or not 1 <= binding["totalBytes"] <= 4 * 1024 * 1024 * 1024:
        raise ValueError("generator-route v8 Core capture-acquisition binding is malformed")
    if (binding["lockSha256"] != capture.get("lockSha256") or
            binding["receiptSha256"] != capture.get("acquisitionReceiptSha256") or
            binding["manifestSha256"] != capture.get("manifestSha256") or
            binding["treeSha256"] != capture.get("treeSha256") or
            binding["fileCount"] != capture.get("fileCount") or
            binding["totalBytes"] != capture.get("totalBytes")):
        raise ValueError("generator-route v8 Core capture-acquisition pins disagree with the capture component")

    encoded = lock.get("pathEncoding") == "percent-utf8-upper-hex-v1"
    capture_rows = []
    sdk_rows = []
    for row in rows:
        raw_path = _INSTALLER.locked_path(row["path"], encoded)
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
    capture_sha = hashlib.sha256(json.dumps(capture_rows, ensure_ascii=False,
        separators=(",", ":")).encode("utf-8")).hexdigest()
    if (len(capture_rows) != capture["fileCount"] or
            sum(row["bytes"] for row in capture_rows) != capture["totalBytes"] or
            capture_sha != capture["treeSha256"]):
        raise ValueError("generator-route v8 capture rows do not match the acquisition tree identity")
    sdk_rows.sort(key=lambda row: row["path"].encode("utf-8"))
    toolchain = core["buildToolchain"]
    sdk_sha = hashlib.sha256(b"circuitweave-csharp-hls-sdk-tree/v1\n" +
        json.dumps(sdk_rows, ensure_ascii=False, separators=(",", ":")).encode("utf-8")).hexdigest()
    if (sdk_sha != toolchain["sdkTreeSha256"] or len(sdk_rows) != toolchain["sdkFileCount"] or
            sum(row["bytes"] for row in sdk_rows) != toolchain["sdkTotalBytes"]):
        raise ValueError("generator-route v8 Core SDK tree differs from the acquired capture SDK")

    if "manifestSha256" not in system:
        return
    expected_artifact_paths = {
        "lockPath": "provenance/system-runtime/system-lock.json",
        "manifestPath": "provenance/system-runtime/inputs.v1.json",
        "receiptPath": "provenance/system-runtime/acquisition-receipt.json",
        "sourceEvidencePath": "provenance/system-runtime/source-evidence.tar.gz",
        "packageFileInventoryPath": "provenance/system-runtime/package-file-inventory.v1.json",
    }
    by_path = {row["path"]: row for row in rows}
    for path_field, raw_path in expected_artifact_paths.items():
        expected_path = (_INSTALLER._PUBLISHER.encode_portable_posix_path(raw_path) if encoded else raw_path)
        row = by_path.get(expected_path)
        sha_field = path_field.removesuffix("Path") + "Sha256"
        if (system.get(path_field) != raw_path or row is None or
                not isinstance(system.get(sha_field), str) or not SHA.fullmatch(system[sha_field]) or
                row["sha256"].lower() != system[sha_field].lower()):
            raise ValueError("generator-route v8 system provenance pin does not match its locked artifact: " + path_field)


def _validate_v8_lock(lock: dict) -> None:
    components = lock.get("components")
    is_v9 = lock.get("schema") == LOCK_SCHEMA_V9
    expected_components = {"core", "capture", "system", "python"} | ({"cgroupHelper"} if is_v9 else set())
    if not isinstance(components, dict) or set(components) != expected_components:
        raise ValueError("generator-route v8 component identities are malformed")
    core, capture, system, python = (components[name] for name in ("core", "capture", "system", "python"))
    if (not isinstance(core, dict) or set(core) != {"lockSha256", "sourceHead", "sourceSnapshotSha256", "buildToolchain"} or
            not isinstance(capture, dict) or set(capture) != {"lockSha256", "sdkVersion", "acquisitionReceiptSha256",
                "manifestSha256", "treeSha256", "fileCount", "totalBytes"} or
            not isinstance(system, dict) or set(system) not in (({
                "lockSha256", "lockPath", "manifestSha256", "manifestPath", "receiptSha256", "receiptPath",
                "treeSha256", "distribution", "release", "architecture", "sourceEvidenceSha256",
                "sourceEvidencePath", "sourceSnapshotSha256", "repositorySignerFingerprint",
                "packageFileInventoryPath", "packageFileInventorySha256"},) if is_v9 else ({"lockSha256"}, {
                "lockSha256", "lockPath", "manifestSha256", "manifestPath", "receiptSha256", "receiptPath",
                "treeSha256", "distribution", "release", "architecture", "sourceEvidenceSha256",
                "sourceEvidencePath", "sourceSnapshotSha256", "repositorySignerFingerprint",
                "packageFileInventoryPath", "packageFileInventorySha256"})) or
            not isinstance(python, dict) or set(python) != {"closureSha256", "filePaths"}):
        raise ValueError("generator-route v8 component identity fields are malformed")
    if (not isinstance(lock.get("sourceHead"), str) or not re.fullmatch(r"[0-9a-f]{40}", lock["sourceHead"]) or
            core.get("sourceHead") != lock["sourceHead"] or
            core.get("sourceSnapshotSha256") != lock.get("sourceSnapshotSha256") or
            core.get("lockSha256") is None or not SHA.fullmatch(core["lockSha256"]) or
            capture.get("sdkVersion") != "11.0.100" or
            type(capture.get("fileCount")) is not int or not 1 <= capture["fileCount"] <= 20_000 or
            type(capture.get("totalBytes")) is not int or not 1 <= capture["totalBytes"] <= 4 * 1024 * 1024 * 1024):
        raise ValueError("generator-route v8 Core or capture component identity is malformed")
    toolchain = core["buildToolchain"]
    toolchain_fields = {"schema", "sdkVersion", "sdkTreeSha256", "sdkFileCount", "sdkTotalBytes",
        "sdkArchiveSha512Expected", "acquisitionManifestSha256Expected", "globalJsonSha256",
        "publishProfile", "captureAcquisition"}
    if (not isinstance(toolchain, dict) or set(toolchain) != toolchain_fields or
            toolchain.get("schema") != "circuitweave.csharp-hls-build-toolchain/v2" or
            toolchain.get("sdkVersion") != "11.0.100" or
            not isinstance(toolchain.get("sdkTreeSha256"), str) or not re.fullmatch(r"[0-9a-f]{64}", toolchain["sdkTreeSha256"]) or
            type(toolchain.get("sdkFileCount")) is not int or not 1 <= toolchain["sdkFileCount"] <= 30_000 or
            type(toolchain.get("sdkTotalBytes")) is not int or not 1 <= toolchain["sdkTotalBytes"] <= 4 * 1024 * 1024 * 1024 or
            toolchain.get("sdkArchiveSha512Expected") !=
                "1bec9cca2ec689b1e80245b84f2b53c9441d1aa6daccf2ceb27490768bffa95954fa585bd275def31069d874d543d9ba9e6591fe9ade2dbd9f34ec5c0fd0050c" or
            toolchain.get("acquisitionManifestSha256Expected") !=
                "1180acf4ed473ee1356761872b0b0394ef6dc42084a457846bab79dffbc9c6ee" or
            not isinstance(toolchain.get("globalJsonSha256"), str) or not SHA.fullmatch(toolchain["globalJsonSha256"]) or
            toolchain.get("publishProfile") != "release-linux-x64-self-contained-v1"):
        raise ValueError("generator-route v8 Core build-toolchain metadata is malformed")
    _validate_v8_capture_binding(lock, lock["files"])

    if "manifestSha256" in system:
        if (system.get("lockPath") != "provenance/system-runtime/system-lock.json" or
                system.get("manifestPath") != "provenance/system-runtime/inputs.v1.json" or
                system.get("receiptPath") != "provenance/system-runtime/acquisition-receipt.json" or
                system.get("sourceEvidencePath") != "provenance/system-runtime/source-evidence.tar.gz" or
                system.get("packageFileInventoryPath") != "provenance/system-runtime/package-file-inventory.v1.json" or
                system.get("distribution") != "ubuntu" or system.get("release") not in ("24.04", "26.04") or
                system.get("architecture") != "amd64" or
                system.get("repositorySignerFingerprint") != "F6ECB3762474EDA9D21B7022871920D1991BC93C"):
            raise ValueError("generator-route v8 system acquisition identity is malformed")
        for field in ("lockSha256", "manifestSha256", "receiptSha256", "treeSha256", "sourceEvidenceSha256",
                      "sourceSnapshotSha256", "packageFileInventorySha256"):
            if not isinstance(system.get(field), str) or not SHA.fullmatch(system[field]):
                raise ValueError("generator-route v8 system provenance digest is malformed: " + field)

    rows_by_path = {}
    previous = ""
    for row in lock["files"]:
        relative = row["path"]
        if not isinstance(relative, str) or not ENCODED_RELATIVE.fullmatch(relative) or (previous and relative <= previous):
            raise ValueError("generator-route v8 file paths are not sorted canonical encoded paths")
        raw_path = _INSTALLER.locked_path(relative, True)
        if _INSTALLER._PUBLISHER.encode_portable_posix_path(raw_path) != relative:
            raise ValueError("generator-route v8 file path encoding is not canonical")
        rows_by_path[relative] = row
        previous = relative
    file_paths = python.get("filePaths")
    if (not isinstance(file_paths, list) or not file_paths or
            any(not isinstance(path, str) or not ENCODED_RELATIVE.fullmatch(path) for path in file_paths) or
            file_paths != sorted(set(file_paths)) or any(path not in rows_by_path for path in file_paths) or
            not isinstance(python.get("closureSha256"), str) or not SHA.fullmatch(python["closureSha256"])):
        raise ValueError("generator-route v8 Python closure identities are malformed")
    python_inventory = [{"path": path, "bytes": rows_by_path[path]["bytes"], "sha256": rows_by_path[path]["sha256"]}
                        for path in file_paths]
    python_sha = hashlib.sha256(json.dumps(python_inventory, ensure_ascii=False,
        separators=(",", ":")).encode("utf-8")).hexdigest()
    if python_sha != python["closureSha256"]:
        raise ValueError("generator-route v8 Python closure identity does not match its locked files")


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--runtime-dir", required=True, type=Path)
    parser.add_argument("--lock-file", required=True, type=Path)
    parser.add_argument("--lock-sha256", required=True, help="external pin for exact installed lock bytes")
    parser.add_argument("--host-pins", required=True)
    parser.add_argument("--trusted-public-key", required=True)
    parser.add_argument("--signing-key-id", required=True)
    parser.add_argument("--distribution", choices=("Ubuntu", "Ubuntu-24.04", "Ubuntu-26.04"), required=True)
    parser.add_argument("--wsl-distribution-name",
                        help="exact registered WSL distribution name; when supplied, emits route profile v3")
    parser.add_argument("--profile-runtime-directory",
                        help="Windows absolute path serialized for Studio to open the installed route runtime")
    parser.add_argument("--profile-runtime-lock-file",
                        help="Windows absolute lock path serialized for Studio to open the route lock")
    parser.add_argument("--profile-host-pins",
                        help="Windows absolute host-pins path serialized for Studio to open")
    parser.add_argument("--profile-trusted-public-key",
                        help="Windows absolute public-key path serialized for Studio to open")
    parser.add_argument("--cgroup-root-wsl", required=True)
    parser.add_argument("--work-root-wsl", required=True)
    parser.add_argument("--budget-directory-wsl", required=True)
    parser.add_argument("--signing-key-wsl", required=True)
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    try:
        use_profile_v3 = args.wsl_distribution_name is not None
        if use_profile_v3:
            if args.distribution not in ("Ubuntu-24.04", "Ubuntu-26.04"):
                raise ValueError("route profile v3 requires a versioned canonical distribution target")
            if args.wsl_distribution_name not in ("Ubuntu", "Ubuntu-24.04", "Ubuntu-26.04"):
                raise ValueError("WSL distribution name must be an exact supported registered-name token")
            profile_path_values = {
                "profile-runtime-directory": args.profile_runtime_directory,
                "profile-runtime-lock-file": args.profile_runtime_lock_file,
                "profile-host-pins": args.profile_host_pins,
                "profile-trusted-public-key": args.profile_trusted_public_key,
            }
            for name, value in profile_path_values.items():
                if (not isinstance(value, str) or not WINDOWS_ABSOLUTE_PATH.fullmatch(value) or
                        any(part in ("", ".", "..") or part.endswith((".", " "))
                            for part in value[3:].split("\\"))):
                    raise ValueError(f"{name} must be a canonical Windows drive-absolute path for Studio")
        elif any(value is not None for value in (args.profile_runtime_directory,
                args.profile_runtime_lock_file, args.profile_host_pins, args.profile_trusted_public_key)):
            raise ValueError("Studio profile path overrides are supported only with route profile v3")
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
        if (not isinstance(lock, dict) or lock.get("schema") not in (LOCK_SCHEMA_V1, LOCK_SCHEMA_V2, LOCK_SCHEMA_V3, LOCK_SCHEMA_V4, LOCK_SCHEMA_V5, LOCK_SCHEMA_V6, LOCK_SCHEMA_V7, LOCK_SCHEMA_V8, LOCK_SCHEMA_V9) or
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
                (lock.get("schema") == LOCK_SCHEMA_V7 and
                 (set(lock) != {"schema", "runtime", "rid", "sourceHead", "sourceSnapshotSha256",
                                "producerImageSha256", "components", "fileCount", "totalBytes", "files", "pathEncoding"} or
                  lock.get("pathEncoding") != "percent-utf8-upper-hex-v1")) or
                (lock.get("schema") == LOCK_SCHEMA_V8 and
                 (set(lock) != {"schema", "runtime", "rid", "sourceHead", "sourceSnapshotSha256",
                                "producerImageSha256", "components", "fileCount", "totalBytes", "files", "pathEncoding"} or
                  lock.get("pathEncoding") != "percent-utf8-upper-hex-v1")) or
                (lock.get("schema") == LOCK_SCHEMA_V9 and
                 (set(lock) != {"schema", "runtime", "rid", "sourceHead", "sourceSnapshotSha256",
                                "producerImageSha256", "components", "fileCount", "totalBytes", "files", "pathEncoding"} or
                  lock.get("pathEncoding") != "percent-utf8-upper-hex-v1")) or
                not isinstance(lock.get("sourceSnapshotSha256"), str) or
                not SHA.fullmatch(lock["sourceSnapshotSha256"])):
            raise ValueError("route runtime lock is not the exact supported v1 contract")
        if verified_lock != lock:
            raise ValueError("route runtime lock changed during validation")
        if lock["schema"] in (LOCK_SCHEMA_V8, LOCK_SCHEMA_V9):
            _validate_v8_lock(lock)
        if lock["schema"] in (LOCK_SCHEMA_V4, LOCK_SCHEMA_V5, LOCK_SCHEMA_V6, LOCK_SCHEMA_V7) or \
                (lock["schema"] in (LOCK_SCHEMA_V8, LOCK_SCHEMA_V9) and "manifestSha256" in lock["components"]["system"]):
            system = lock["components"]["system"]
            # A WSL installation created from the generic Ubuntu package is named
            # "Ubuntu" even when its immutable lock records a versioned release.
            expected_release = ({"Ubuntu-24.04": "24.04", "Ubuntu-26.04": "26.04"}.get(args.distribution)
                                if args.distribution != "Ubuntu" else system.get("release"))
            if (expected_release is None or system.get("distribution") != "ubuntu" or
                    expected_release not in ("24.04", "26.04") or
                    system.get("release") != expected_release or system.get("architecture") != "amd64"):
                raise ValueError("host distribution must match the pinned v4-v6 system runtime identity")
            if lock["schema"] in (LOCK_SCHEMA_V5, LOCK_SCHEMA_V6, LOCK_SCHEMA_V7, LOCK_SCHEMA_V8, LOCK_SCHEMA_V9) and "manifestSha256" in system:
                expected_fields = {"lockSha256", "lockPath", "manifestSha256", "manifestPath", "receiptSha256",
                    "receiptPath", "treeSha256", "distribution", "release", "architecture",
                    "sourceEvidenceSha256", "sourceEvidencePath", "sourceSnapshotSha256",
                    "repositorySignerFingerprint"}
                if lock["schema"] in (LOCK_SCHEMA_V6, LOCK_SCHEMA_V7, LOCK_SCHEMA_V8, LOCK_SCHEMA_V9):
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
        if (not args.cgroup_root_wsl.startswith("/sys/fs/cgroup/") or
                any(part in ("", ".") for part in args.cgroup_root_wsl.split("/")[1:])):
            raise ValueError("cgroup root must be a canonical path beneath /sys/fs/cgroup")
        profile = {
            "schema": (PROFILE_SCHEMA_V3 if use_profile_v3 else
                       PROFILE_SCHEMA_V2 if lock["schema"] in (LOCK_SCHEMA_V2, LOCK_SCHEMA_V3, LOCK_SCHEMA_V4, LOCK_SCHEMA_V5, LOCK_SCHEMA_V6, LOCK_SCHEMA_V7, LOCK_SCHEMA_V8, LOCK_SCHEMA_V9) else PROFILE_SCHEMA_V1),
            "distribution": args.distribution,
            "runtimeDirectory": str(runtime), "runtimeLockFilePath": str(lock_path),
            "runtimeLockSha256": lock_sha, "runtimeSourceSnapshotSha256": lock["sourceSnapshotSha256"],
            "hostPinsPath": str(host_pins), "hostPinsSha256": host_pins_sha,
            "trustedPublicKeyPath": str(trusted_key), "trustedPublicKeySha256": digest(trusted_key),
            "signingKeyId": args.signing_key_id,
            "cgroupRootWsl": args.cgroup_root_wsl, "workRootWsl": args.work_root_wsl,
            "budgetDirectoryWsl": args.budget_directory_wsl, "signingKeyWsl": args.signing_key_wsl,
        }
        if use_profile_v3:
            if lock["schema"] == LOCK_SCHEMA_V1:
                raise ValueError("route profile v3 requires a route lock with an explicit producer image identity")
            profile["wslDistributionName"] = args.wsl_distribution_name
            profile["runtimeDirectory"] = args.profile_runtime_directory
            profile["runtimeLockFilePath"] = args.profile_runtime_lock_file
            profile["hostPinsPath"] = args.profile_host_pins
            profile["trustedPublicKeyPath"] = args.profile_trusted_public_key
        if lock["schema"] in (LOCK_SCHEMA_V2, LOCK_SCHEMA_V3, LOCK_SCHEMA_V4, LOCK_SCHEMA_V5, LOCK_SCHEMA_V6, LOCK_SCHEMA_V7, LOCK_SCHEMA_V8, LOCK_SCHEMA_V9):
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
