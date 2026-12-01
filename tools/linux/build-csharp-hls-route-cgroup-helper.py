#!/usr/bin/env python3
"""Rebuild the Studio-pinned cgroup directory helper as a versioned Core input."""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import platform
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path, PurePosixPath


PIN_PATH = Path(__file__).with_name("pins") / "csharp-hls-route-cgroup-helper-inputs.v1.json"
LOCK_SCHEMA = "circuitweave.csharp-hls-route-cgroup-helper-runtime-lock/v1"
RECEIPT_SCHEMA = "circuitweave.csharp-hls-route-cgroup-helper-build-receipt/v1"
SOURCE_SNAPSHOT_DOMAIN = b"circuitweave.csharp-hls-route-cgroup-helper-source-snapshot/v1\n"
MAX_SOURCE_BYTES = 2 * 1024 * 1024
MAX_LICENSE_BYTES = 2 * 1024 * 1024
MAX_LOCK_BYTES = 1024 * 1024
MAX_OUTPUT_BYTES = 8 * 1024 * 1024
MAX_TOOLCHAIN_FILE_BYTES = 512 * 1024 * 1024


class Refused(ValueError):
    pass


def sha256(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def canonical_json(value: object) -> bytes:
    return (json.dumps(value, ensure_ascii=False, sort_keys=True, separators=(",", ":")) + "\n").encode("utf-8")


def require_sha(value: object, field: str) -> str:
    if not isinstance(value, str) or len(value) != 64 or any(ch not in "0123456789abcdef" for ch in value):
        raise Refused(f"{field} must be a lowercase SHA-256")
    return value


def checked_json(path: Path, maximum: int) -> dict:
    data = path.read_bytes()
    if len(data) > maximum:
        raise Refused(f"JSON input exceeds its byte bound: {path.name}")
    try:
        value = json.loads(data)
    except (UnicodeDecodeError, json.JSONDecodeError) as error:
        raise Refused(f"JSON input is malformed: {path.name}") from error
    if not isinstance(value, dict):
        raise Refused(f"JSON input must be an object: {path.name}")
    return value


def git_blob(repo: Path, revision: str, relative_path: str) -> bytes:
    if not repo.is_dir() or repo.is_symlink():
        raise Refused("source repository must be an existing real directory")
    try:
        result = subprocess.run(
            ["git", "-C", str(repo), "show", f"{revision}:{relative_path}"],
            check=False, stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=30,
            env={"PATH": "/usr/bin:/bin", "LC_ALL": "C", "LANG": "C"})
    except (OSError, subprocess.TimeoutExpired) as error:
        raise Refused("cannot read pinned source bytes from the source Git object") from error
    if result.returncode != 0:
        raise Refused("pinned source revision/path is unavailable in the source Git repository")
    return result.stdout


def verify_source(repo: Path, pin: dict) -> tuple[bytes, bytes, str]:
    commit = pin.get("sourceCommit")
    source_path = pin.get("sourcePath")
    license_path = pin.get("licensePath")
    if not isinstance(commit, str) or len(commit) != 40 or any(ch not in "0123456789abcdef" for ch in commit):
        raise Refused("source commit pin is malformed")
    for field, value in (("sourcePath", source_path), ("licensePath", license_path)):
        if not isinstance(value, str) or not value or "\\" in value:
            raise Refused(f"{field} is malformed")
        parsed = PurePosixPath(value)
        if parsed.is_absolute() or any(part in ("", ".", "..") for part in parsed.parts):
            raise Refused(f"{field} is not a safe repository-relative path")

    source = git_blob(repo, commit, source_path)
    license_bytes = git_blob(repo, commit, license_path)
    if not 1 <= len(source) <= MAX_SOURCE_BYTES or not 1 <= len(license_bytes) <= MAX_LICENSE_BYTES:
        raise Refused("pinned source or license is outside its size bound")
    source_sha = require_sha(pin.get("sourceSha256"), "sourceSha256")
    license_sha = require_sha(pin.get("licenseSha256"), "licenseSha256")
    if sha256(source) != source_sha or sha256(license_bytes) != license_sha:
        raise Refused("source or license bytes differ from the Core content pin")
    working_source = repo.joinpath(*PurePosixPath(source_path).parts)
    working_license = repo.joinpath(*PurePosixPath(license_path).parts)
    if not working_source.is_file() or working_source.is_symlink() or working_source.read_bytes() != source:
        raise Refused("source checkout bytes differ from the pinned source commit")
    if not working_license.is_file() or working_license.is_symlink() or working_license.read_bytes() != license_bytes:
        raise Refused("license checkout bytes differ from the pinned source commit")
    rows = sorted([
        (source_path, len(source), source_sha),
        (license_path, len(license_bytes), license_sha),
    ], key=lambda row: row[0].encode("utf-8"))
    snapshot = SOURCE_SNAPSHOT_DOMAIN + b"".join(
        f"{path}\t{size}\t{digest}\n".encode("utf-8") for path, size, digest in rows)
    return source, license_bytes, sha256(snapshot)


def verify_bundle(bundle_root: Path, lock_sha256: str, pin_path: Path = PIN_PATH) -> tuple[dict, list[dict]]:
    root = bundle_root.resolve(strict=True)
    if not root.is_dir() or bundle_root.is_symlink():
        raise Refused("helper bundle root must be a real directory")
    expected_lock_sha = require_sha(lock_sha256, "external helper lock SHA-256")
    lock_path = root / "csharp-hls-cgroup-helper-runtime-lock.v1.json"
    if not lock_path.is_file() or lock_path.is_symlink():
        raise Refused("helper runtime lock is missing or indirect")
    lock_bytes = lock_path.read_bytes()
    if len(lock_bytes) > MAX_LOCK_BYTES or sha256(lock_bytes) != expected_lock_sha:
        raise Refused("helper runtime lock is oversized or differs from its external SHA pin")
    lock = checked_json(lock_path, MAX_LOCK_BYTES)
    if canonical_json(lock) != lock_bytes:
        raise Refused("helper runtime lock is not canonically encoded")
    expected_lock_fields = {
        "schema", "component", "sourceRepository", "sourceCommit", "sourcePath", "sourceSha256",
        "sourceSnapshotSha256", "licensePath", "licenseSha256", "buildReceiptPath",
        "buildReceiptSha256", "toolchainIdentitySha256", "binaryPath", "binaryBytes", "binarySha256",
        "fileCount", "totalBytes", "files",
    }
    if set(lock) != expected_lock_fields or lock.get("schema") != LOCK_SCHEMA or lock.get("component") != "cw-cgroup-dir":
        raise Refused("helper runtime lock does not match the v1 contract")
    pin = checked_json(pin_path, 64 * 1024)
    for field in ("sourceRepository", "sourceCommit", "sourcePath", "sourceSha256", "licensePath",
                  "licenseSha256", "binaryPath", "binaryBytes", "binarySha256"):
        if lock.get(field) != pin.get(field):
            raise Refused("helper runtime lock differs from the Core content pin: " + field)
    source_sha = require_sha(lock.get("sourceSha256"), "sourceSha256")
    license_sha = require_sha(lock.get("licenseSha256"), "licenseSha256")
    source_snapshot_sha = require_sha(lock.get("sourceSnapshotSha256"), "sourceSnapshotSha256")
    build_receipt_sha = require_sha(lock.get("buildReceiptSha256"), "buildReceiptSha256")
    toolchain_identity_sha = require_sha(lock.get("toolchainIdentitySha256"), "toolchainIdentitySha256")
    binary_sha = require_sha(lock.get("binarySha256"), "binarySha256")
    if lock.get("buildReceiptPath") != "provenance/cw-cgroup-dir/build-receipt.v1.json" or \
            lock.get("fileCount") != 4 or lock.get("binaryBytes") != pin.get("binaryBytes") or \
            not isinstance(lock.get("totalBytes"), int) or isinstance(lock.get("totalBytes"), bool):
        raise Refused("helper runtime lock paths or counters are malformed")

    rows = lock.get("files")
    expected_paths = {
        "provenance/cw-cgroup-dir/LICENSE",
        "provenance/cw-cgroup-dir/build-receipt.v1.json",
        "provenance/cw-cgroup-dir/source.c",
        "usr/bin/cw-cgroup-dir",
    }
    if not isinstance(rows, list) or len(rows) != 4:
        raise Refused("helper runtime lock file inventory is malformed")
    if rows != sorted(rows, key=lambda row: row.get("path", "").encode("utf-8") if isinstance(row, dict) and isinstance(row.get("path"), str) else b""):
        raise Refused("helper runtime lock file inventory is not sorted by UTF-8 path bytes")
    validated_rows: list[dict] = []
    seen: set[str] = set()
    total_bytes = 0
    for row in rows:
        if not isinstance(row, dict) or set(row) != {"path", "bytes", "sha256"}:
            raise Refused("helper file inventory row has an unexpected shape")
        relative = row["path"]
        if not isinstance(relative, str) or relative not in expected_paths or relative in seen:
            raise Refused("helper file inventory contains an unknown or duplicate path")
        seen.add(relative)
        digest = require_sha(row["sha256"], "helper file SHA-256")
        if not isinstance(row["bytes"], int) or isinstance(row["bytes"], bool) or not 1 <= row["bytes"] <= MAX_OUTPUT_BYTES:
            raise Refused("helper file inventory byte count is malformed")
        path = root.joinpath(*PurePosixPath(relative).parts)
        if not path.is_file() or path.is_symlink() or path.stat().st_size != row["bytes"]:
            raise Refused("helper bundle file is missing, indirect, or has a different size: " + relative)
        if sha256(path.read_bytes()) != digest:
            raise Refused("helper bundle file SHA differs from its lock row: " + relative)
        if relative == "usr/bin/cw-cgroup-dir" and not (path.stat().st_mode & 0o111):
            raise Refused("rebuilt cgroup helper is not executable")
        total_bytes += row["bytes"]
        validated_rows.append({"path": relative, "bytes": row["bytes"], "sha256": digest})
    if seen != expected_paths or total_bytes != lock.get("totalBytes"):
        raise Refused("helper bundle inventory is incomplete or has a different aggregate size")
    validated_rows.sort(key=lambda row: row["path"].encode("utf-8"))

    source_path = root / "provenance/cw-cgroup-dir/source.c"
    license_path = root / "provenance/cw-cgroup-dir/LICENSE"
    source_data = source_path.read_bytes()
    license_data = license_path.read_bytes()
    if sha256(source_data) != source_sha or sha256(license_data) != license_sha:
        raise Refused("helper bundle source or license SHA disagrees with the top-level lock")
    source_rows = sorted([
        (lock["sourcePath"], len(source_data), source_sha),
        (lock["licensePath"], len(license_data), license_sha),
    ], key=lambda row: row[0].encode("utf-8"))
    snapshot_bytes = SOURCE_SNAPSHOT_DOMAIN + b"".join(
        f"{path}\t{size}\t{digest}\n".encode("utf-8") for path, size, digest in source_rows)
    if sha256(snapshot_bytes) != source_snapshot_sha:
        raise Refused("helper source snapshot identity does not match its bundled source and license")

    receipt_path = root / lock["buildReceiptPath"]
    receipt_bytes = receipt_path.read_bytes()
    if sha256(receipt_bytes) != build_receipt_sha:
        raise Refused("helper build receipt SHA differs from its top-level lock")
    receipt = checked_json(receipt_path, 256 * 1024)
    receipt_fields = {
        "schema", "sourceRepository", "sourceCommit", "sourcePath", "sourceSha256", "sourceSnapshotSha256",
        "licensePath", "licenseSha256", "target", "toolchain", "toolchainIdentitySha256",
        "buildArguments", "buildCommand", "environment", "reproducibility", "binaryPath", "binaryBytes",
        "binarySha256", "binaryBuildIdSha1",
    }
    if set(receipt) != receipt_fields or canonical_json(receipt) != receipt_bytes or \
            receipt.get("schema") != RECEIPT_SCHEMA:
        raise Refused("helper build receipt does not match the v1 exact-field canonical contract")
    for field in ("sourceRepository", "sourceCommit", "sourcePath", "sourceSha256", "sourceSnapshotSha256",
                  "licensePath", "licenseSha256", "toolchainIdentitySha256", "binaryPath", "binaryBytes", "binarySha256"):
        if receipt.get(field) != lock.get(field):
            raise Refused("helper build receipt disagrees with its top-level lock: " + field)
    if receipt.get("buildArguments") != ["-static-pie", "-O2"] or \
            receipt.get("buildCommand") != ["/usr/bin/gcc-13", "-static-pie", "-O2", "-o",
                "<output>/usr/bin/cw-cgroup-dir", "<source>/wsl-cgroup-dir.c"] or \
            receipt.get("environment") != {"PATH": "/usr/bin:/bin", "LC_ALL": "C", "LANG": "C"} or \
            receipt.get("reproducibility") != "two-clean-builds-byte-identical":
        raise Refused("helper build recipe or reproducibility statement is malformed")
    if receipt.get("binaryBuildIdSha1") != pin.get("buildIdSha1") or \
            receipt.get("target") != pin.get("target"):
        raise Refused("helper binary build ID or target differs from the reviewed content pin")
    if not isinstance(receipt.get("toolchain"), dict) or \
            sha256(canonical_json(receipt["toolchain"])) != toolchain_identity_sha:
        raise Refused("helper toolchain identity digest does not match the build receipt")
    binary_row = next(row for row in validated_rows if row["path"] == lock["binaryPath"])
    if binary_row["sha256"] != binary_sha or binary_row["bytes"] != lock["binaryBytes"]:
        raise Refused("helper binary identity disagrees with the runtime inventory")
    expected_paths_on_disk = expected_paths | {"csharp-hls-cgroup-helper-runtime-lock.v1.json"}
    actual_paths: set[str] = set()
    for directory, subdirectories, filenames in os.walk(root, followlinks=False):
        base = Path(directory)
        for name in subdirectories:
            if (base / name).is_symlink():
                raise Refused("helper bundle contains a symbolic-link directory")
        for name in filenames:
            path = base / name
            if path.is_symlink() or not path.is_file():
                raise Refused("helper bundle contains an unsupported file object")
            actual_paths.add(path.relative_to(root).as_posix())
    if actual_paths != expected_paths_on_disk:
        raise Refused("helper bundle contains missing or unpinned files")
    return lock, validated_rows


def verify_host(pin: dict) -> tuple[dict, list[dict]]:
    target = pin.get("target")
    if not isinstance(target, dict) or target != {
        "distribution": "Ubuntu", "release": "24.04", "architecture": "x86_64"}:
        raise Refused("target pin is malformed")
    try:
        release = Path("/etc/os-release").read_text(encoding="utf-8")
    except OSError as error:
        raise Refused("cannot read the host distribution identity") from error
    if 'ID="ubuntu"' not in release and "ID=ubuntu" not in release:
        raise Refused("builder requires Ubuntu")
    if 'VERSION_ID="24.04"' not in release and "VERSION_ID=24.04" not in release:
        raise Refused("builder requires Ubuntu 24.04")
    if platform.machine() != "x86_64":
        raise Refused("builder requires x86_64")

    toolchain = pin.get("toolchain")
    if not isinstance(toolchain, dict) or toolchain.get("compiler") != "gcc-13":
        raise Refused("toolchain pin is malformed")
    compiler = Path("/usr/bin/gcc-13")
    if not compiler.is_file() or str(compiler.resolve()) != "/usr/bin/x86_64-linux-gnu-gcc-13":
        raise Refused("pinned gcc-13 command does not resolve to the reviewed compiler executable")
    expected_version = toolchain.get("compilerVersion")
    expected_package_versions = {
        "gcc-13": toolchain.get("compilerPackageVersion"),
        "cpp-13": toolchain.get("cppPackageVersion"),
        "binutils": toolchain.get("binutilsPackageVersion"),
        "libc6-dev": toolchain.get("libcDevPackageVersion"),
    }
    observed_packages: dict[str, str] = {}
    for package, expected in expected_package_versions.items():
        if not isinstance(expected, str) or not expected:
            raise Refused(f"toolchain package pin is malformed: {package}")
        try:
            result = subprocess.run(["dpkg-query", "-W", "-f=${Version}", package],
                check=False, stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=10,
                text=True, encoding="utf-8", env={"PATH": "/usr/bin:/bin", "LC_ALL": "C", "LANG": "C"})
        except (OSError, subprocess.TimeoutExpired) as error:
            raise Refused(f"cannot query pinned toolchain package: {package}") from error
        version = result.stdout.strip()
        if result.returncode != 0 or version != expected:
            raise Refused(f"toolchain package version mismatch: {package}")
        observed_packages[package] = version
    try:
        version_result = subprocess.run([str(compiler), "-dumpfullversion"], check=False,
            stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=10, text=True,
            encoding="utf-8", env={"PATH": "/usr/bin:/bin", "LC_ALL": "C", "LANG": "C"})
        target_result = subprocess.run([str(compiler), "-dumpmachine"], check=False,
            stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=10, text=True,
            encoding="utf-8", env={"PATH": "/usr/bin:/bin", "LC_ALL": "C", "LANG": "C"})
    except (OSError, subprocess.TimeoutExpired) as error:
        raise Refused("cannot inspect pinned gcc-13") from error
    if version_result.returncode or version_result.stdout.strip() != expected_version or \
            target_result.returncode or target_result.stdout.strip() != "x86_64-linux-gnu":
        raise Refused("gcc-13 version or target differs from the Core pin")

    tool_files = toolchain.get("files")
    if not isinstance(tool_files, list) or not 1 <= len(tool_files) <= 64:
        raise Refused("toolchain closure file list is malformed")
    observed_files: list[dict] = []
    seen_paths: set[str] = set()
    for item in tool_files:
        if not isinstance(item, dict) or set(item) != {"path", "sha256"}:
            raise Refused("toolchain closure row has an unexpected shape")
        path_text = item["path"]
        if not isinstance(path_text, str) or not path_text.startswith("/usr/") or path_text in seen_paths:
            raise Refused("toolchain closure path is malformed or duplicated")
        seen_paths.add(path_text)
        path = Path(path_text)
        expected_sha = require_sha(item["sha256"], "toolchain file sha256")
        try:
            resolved_path = path.resolve(strict=True)
        except OSError as error:
            raise Refused("toolchain closure path cannot be resolved: " + path_text) from error
        if not path.is_file() or not str(resolved_path).startswith("/usr/") or path.stat().st_size > MAX_TOOLCHAIN_FILE_BYTES:
            raise Refused("toolchain closure file is missing, indirect, or oversized: " + path_text)
        observed_sha = sha256(path.read_bytes())
        if observed_sha != expected_sha:
            raise Refused("toolchain closure file SHA differs from the Core pin: " + path_text)
        observed_files.append({"path": path_text, "bytes": path.stat().st_size, "sha256": observed_sha})

    toolchain_identity = {
        "schema": "circuitweave.csharp-hls-route-cgroup-helper-toolchain/v1",
        "distribution": "Ubuntu 24.04",
        "architecture": "x86_64",
        "compiler": "gcc-13",
        "compilerVersion": expected_version,
        "packages": observed_packages,
        "files": sorted(observed_files, key=lambda row: row["path"].encode("utf-8")),
        "environment": {"PATH": "/usr/bin:/bin", "LC_ALL": "C", "LANG": "C"},
    }
    return toolchain_identity, observed_files


def build_bundle(source_repo: Path, output_directory: Path, pin_path: Path = PIN_PATH) -> dict:
    if not sys.platform.startswith("linux"):
        raise Refused("the helper build is supported only on Linux")
    pin = checked_json(pin_path, 64 * 1024)
    expected_pin_fields = {
        "schema", "sourceRepository", "sourceCommit", "sourcePath", "sourceSha256",
        "licensePath", "licenseSha256", "binaryPath", "binaryBytes", "binarySha256",
        "buildIdSha1", "target", "toolchain", "buildArguments",
    }
    if set(pin) != expected_pin_fields or pin.get("schema") != "circuitweave.csharp-hls-route-cgroup-helper-inputs/v1":
        raise Refused("Core helper input pin has an unexpected schema or field set")
    source, license_bytes, source_snapshot_sha = verify_source(source_repo.resolve(), pin)
    toolchain, toolchain_files = verify_host(pin)
    if pin.get("buildArguments") != ["-static-pie", "-O2"]:
        raise Refused("build arguments differ from the reviewed static-PIE recipe")
    binary_path = pin.get("binaryPath")
    binary_sha = require_sha(pin.get("binarySha256"), "binarySha256")
    binary_bytes = pin.get("binaryBytes")
    if binary_path != "usr/bin/cw-cgroup-dir" or not isinstance(binary_bytes, int) or binary_bytes <= 0:
        raise Refused("binary output pin is malformed")
    destination = output_directory.absolute()
    if destination.exists() or destination.is_symlink():
        raise Refused("output directory already exists")
    parent = destination.parent
    if not parent.is_dir() or parent.is_symlink():
        raise Refused("output parent must be an existing real directory")

    staging = Path(tempfile.mkdtemp(prefix="." + destination.name + ".stage-", dir=parent))
    try:
        source_file = staging / "build-input/wsl-cgroup-dir.c"
        source_evidence_file = staging / "provenance/cw-cgroup-dir/source.c"
        license_file = staging / "provenance/cw-cgroup-dir/LICENSE"
        source_file.parent.mkdir(parents=True, exist_ok=True)
        license_file.parent.mkdir(parents=True, exist_ok=True)
        source_file.write_bytes(source)
        source_evidence_file.write_bytes(source)
        license_file.write_bytes(license_bytes)
        first_dir = Path(tempfile.mkdtemp(prefix="cw-cgroup-helper-build-a-"))
        second_dir = Path(tempfile.mkdtemp(prefix="cw-cgroup-helper-build-b-"))
        try:
            compiler = "/usr/bin/gcc-13"
            clean_env = {"PATH": "/usr/bin:/bin", "LC_ALL": "C", "LANG": "C"}
            first = first_dir / "cw-cgroup-dir"
            second = second_dir / "cw-cgroup-dir"
            command = [compiler, "-static-pie", "-O2", "-o"]
            for output in (first, second):
                try:
                    result = subprocess.run([*command, str(output), str(source_file)],
                        cwd=staging, check=False, stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                        timeout=120, env=clean_env)
                except (OSError, subprocess.TimeoutExpired) as error:
                    raise Refused("pinned gcc-13 build invocation failed") from error
                if result.returncode != 0 or result.stdout:
                    raise Refused("pinned gcc-13 build did not complete cleanly: " +
                        result.stderr.decode("utf-8", errors="replace")[:2048])
            first_data = first.read_bytes()
            second_data = second.read_bytes()
            if not first_data or len(first_data) > MAX_OUTPUT_BYTES or first_data != second_data:
                raise Refused("two clean helper builds were not byte-identical")
            if len(first_data) != binary_bytes or sha256(first_data) != binary_sha:
                raise Refused("rebuilt helper differs from the Core byte/size pin")
        finally:
            shutil.rmtree(first_dir)
            shutil.rmtree(second_dir)

        runtime_binary = staging / binary_path
        runtime_binary.parent.mkdir(parents=True, exist_ok=True)
        runtime_binary.write_bytes(first_data)
        runtime_binary.chmod(0o755)
        shutil.rmtree(staging / "build-input")
        receipt = {
            "schema": RECEIPT_SCHEMA,
            "sourceRepository": pin["sourceRepository"],
            "sourceCommit": pin["sourceCommit"],
            "sourcePath": pin["sourcePath"],
            "sourceSha256": pin["sourceSha256"],
            "sourceSnapshotSha256": source_snapshot_sha,
            "licensePath": pin["licensePath"],
            "licenseSha256": pin["licenseSha256"],
            "target": pin["target"],
            "toolchain": toolchain,
            "toolchainIdentitySha256": sha256(canonical_json(toolchain)),
            "buildArguments": pin["buildArguments"],
            "buildCommand": ["/usr/bin/gcc-13", "-static-pie", "-O2",
                "-o", "<output>/usr/bin/cw-cgroup-dir", "<source>/wsl-cgroup-dir.c"],
            "environment": {"PATH": "/usr/bin:/bin", "LC_ALL": "C", "LANG": "C"},
            "reproducibility": "two-clean-builds-byte-identical",
            "binaryPath": binary_path,
            "binaryBytes": len(first_data),
            "binarySha256": sha256(first_data),
            "binaryBuildIdSha1": pin["buildIdSha1"],
        }
        receipt_bytes = canonical_json(receipt)
        receipt_path = staging / "provenance/cw-cgroup-dir/build-receipt.v1.json"
        receipt_path.write_bytes(receipt_bytes)

        bundle_paths = [
            "provenance/cw-cgroup-dir/LICENSE",
            "provenance/cw-cgroup-dir/build-receipt.v1.json",
            "provenance/cw-cgroup-dir/source.c",
            binary_path,
        ]
        rows = []
        total_bytes = 0
        for relative in sorted(bundle_paths, key=lambda value: value.encode("utf-8")):
            data = (staging / relative).read_bytes()
            total_bytes += len(data)
            rows.append({"path": relative, "bytes": len(data), "sha256": sha256(data)})
        lock = {
            "schema": LOCK_SCHEMA,
            "component": "cw-cgroup-dir",
            "sourceRepository": pin["sourceRepository"],
            "sourceCommit": pin["sourceCommit"],
            "sourcePath": pin["sourcePath"],
            "sourceSha256": pin["sourceSha256"],
            "sourceSnapshotSha256": source_snapshot_sha,
            "licensePath": pin["licensePath"],
            "licenseSha256": pin["licenseSha256"],
            "buildReceiptPath": "provenance/cw-cgroup-dir/build-receipt.v1.json",
            "buildReceiptSha256": sha256(receipt_bytes),
            "toolchainIdentitySha256": receipt["toolchainIdentitySha256"],
            "binaryPath": binary_path,
            "binaryBytes": len(first_data),
            "binarySha256": sha256(first_data),
            "fileCount": len(rows),
            "totalBytes": total_bytes,
            "files": rows,
        }
        lock_bytes = canonical_json(lock)
        if len(lock_bytes) > MAX_LOCK_BYTES:
            raise Refused("helper runtime lock exceeds its byte bound")
        (staging / "csharp-hls-cgroup-helper-runtime-lock.v1.json").write_bytes(lock_bytes)
        if destination.exists() or destination.is_symlink():
            raise Refused("output directory appeared during build")
        os.rename(staging, destination)
        staging = None  # type: ignore[assignment]
        return {
            "status": "BuiltCandidate",
            "bundleDirectory": str(destination),
            "lockSha256": sha256(lock_bytes),
            "sourceSnapshotSha256": source_snapshot_sha,
            "toolchainIdentitySha256": receipt["toolchainIdentitySha256"],
            "binarySha256": sha256(first_data),
            "binaryBytes": len(first_data),
            "reproducibility": receipt["reproducibility"],
            "redistribution": "GPL-3 source and LICENSE included; downstream GPL obligations are not assessed by this build tool",
        }
    finally:
        if staging is not None and staging.exists():
            shutil.rmtree(staging)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source-repository", required=True, type=Path)
    parser.add_argument("--output-directory", required=True, type=Path)
    args = parser.parse_args()
    try:
        result = build_bundle(args.source_repository, args.output_directory)
    except (Refused, OSError) as error:
        print(json.dumps({"status": "Refused", "code": "CWHLS4010", "message": str(error)},
            ensure_ascii=False, separators=(",", ":")), file=sys.stderr)
        return 2
    print(json.dumps(result, ensure_ascii=False, separators=(",", ":")))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
