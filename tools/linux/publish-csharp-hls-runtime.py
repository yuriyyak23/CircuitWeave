#!/usr/bin/env python3
"""Publish the self-contained Core C# HLS Linux runtime and its Studio lock."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import stat
import subprocess
import sys
import tempfile


LOCK_SCHEMA = "circuitweave.csharp-hls-runtime-lock/v2"
LOCK_SCHEMA_V3 = "circuitweave.csharp-hls-runtime-lock/v3"
LOCK_SCHEMA_V4 = "circuitweave.csharp-hls-runtime-lock/v4"
SDK_VERSION = "11.0.101"
SDK_MANIFEST = Path(__file__).resolve().parent / "pins" / "csharp-hls-core-sdk-inputs.v2.json"
CAPTURE_LOCK_NAME = "csharp-hls-capture-runtime-lock.json"
CAPTURE_RECEIPT_NAME = "csharp-hls-capture-runtime-acquisition-receipt.json"
PUBLISH_PROFILE = "release-linux-x64-self-contained-v1"
MAX_FILES = 1024
MAX_FILE_BYTES = 128 * 1024 * 1024
MAX_TOTAL_BYTES = 512 * 1024 * 1024
MAX_SDK_FILES = 30_000
MAX_SDK_TOTAL_BYTES = 4 * 1024 * 1024 * 1024


def sha256(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def valid_sha256(value: object) -> bool:
    return isinstance(value, str) and len(value) == 64 and all(char in "0123456789abcdef" for char in value)


def locked_project_closure(repo: Path, dotnet: str, project: Path) -> list[tuple[Path, Path, str]]:
    """Evaluate the publish graph and require a hash-pinned NuGet lock for every node."""
    repo = repo.resolve(strict=True)
    project = project.resolve(strict=True)
    dotnet_command = shutil.which(dotnet) or dotnet
    dotnet_path = Path(dotnet_command).resolve(strict=True)
    pending = [project]
    seen: set[Path] = set()
    inventory: list[tuple[Path, Path, str]] = []

    while pending:
        current = pending.pop()
        current = current.resolve(strict=True)
        try:
            current.relative_to(repo)
        except ValueError as error:
            raise RuntimeError("Core producer project-reference closure escapes the repository") from error
        if current in seen:
            continue
        if len(seen) >= 128:
            raise RuntimeError("Core producer project-reference closure exceeds 128 projects")
        if current.is_symlink() or not current.is_file() or current.suffix.lower() != ".csproj":
            raise RuntimeError("Core producer project-reference closure contains an invalid project")
        seen.add(current)

        lock_path = current.parent / "packages.lock.json"
        if lock_path.is_symlink() or not lock_path.is_file():
            raise RuntimeError(f"Core producer restore lock is missing: {lock_path}")
        lock_bytes = lock_path.read_bytes()
        if not 1 <= len(lock_bytes) <= 4 * 1024 * 1024:
            raise RuntimeError(f"Core producer restore lock has an invalid size: {lock_path}")

        def unique_object(pairs):
            result = {}
            for key, value in pairs:
                if key in result:
                    raise RuntimeError("Core producer restore lock contains a duplicate property")
                result[key] = value
            return result

        try:
            lock = json.loads(lock_bytes.decode("utf-8"), object_pairs_hook=unique_object)
        except (UnicodeDecodeError, json.JSONDecodeError) as error:
            raise RuntimeError(f"Core producer restore lock is not valid UTF-8 JSON: {lock_path}") from error
        dependencies = lock.get("dependencies") if isinstance(lock, dict) else None
        expected_targets = {"net11.0", "net11.0/linux-x64"}
        if (not isinstance(lock, dict) or lock.get("version") != 2 or
                not isinstance(dependencies, dict) or set(dependencies) != expected_targets):
            raise RuntimeError(f"Core producer restore lock is not a complete net11.0/linux-x64 lock: {lock_path}")
        for target in expected_targets:
            packages = dependencies[target]
            if not isinstance(packages, dict):
                raise RuntimeError(f"Core producer restore lock target is malformed: {lock_path}")
            for package_id, row in packages.items():
                if not isinstance(package_id, str) or not package_id or not isinstance(row, dict):
                    raise RuntimeError(f"Core producer restore lock contains a malformed dependency: {lock_path}")
                if row.get("type") == "Project":
                    if not isinstance(row.get("dependencies", {}), dict):
                        raise RuntimeError(f"Core producer restore lock contains a malformed project edge: {lock_path}")
                elif (row.get("type") not in ("Direct", "Transitive", "CentralTransitive") or
                      not isinstance(row.get("resolved"), str) or
                      not isinstance(row.get("contentHash"), str) or not row["contentHash"]):
                    raise RuntimeError(f"Core producer restore lock lacks resolved package content hashes: {lock_path}")
        inventory.append((current, lock_path, sha256(lock_bytes)))

        result = subprocess.run([
            str(dotnet_path), "msbuild", str(current), "-getItem:ProjectReference",
            "-p:Configuration=Release", "-p:TargetFramework=net11.0",
            "-p:RuntimeIdentifier=linux-x64", "-p:SelfContained=true",
        ], cwd=repo, check=True, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)
        try:
            evaluated = json.loads(result.stdout)
        except json.JSONDecodeError as error:
            raise RuntimeError("MSBuild project-reference evaluation did not return JSON") from error
        item_rows = evaluated.get("Items", {}).get("ProjectReference", []) if isinstance(evaluated, dict) else None
        if not isinstance(item_rows, list):
            raise RuntimeError("MSBuild project-reference evaluation returned a malformed item list")
        for row in item_rows:
            if not isinstance(row, dict):
                raise RuntimeError("MSBuild project-reference evaluation returned a malformed row")
            if row.get("AdditionalProperties") or row.get("GlobalPropertiesToRemove"):
                raise RuntimeError("Core producer publication does not admit ProjectReference global-property mutations")
            full_path = row.get("FullPath")
            if not isinstance(full_path, str) or not full_path:
                raise RuntimeError("MSBuild project-reference evaluation omitted FullPath")
            reference = Path(full_path)
            if not reference.is_absolute():
                raise RuntimeError("MSBuild project-reference FullPath is not absolute")
            pending.append(reference)

    inventory.sort(key=lambda row: row[0].relative_to(repo).as_posix().encode("utf-8"))
    return inventory


def locked_publish_command(dotnet: str, project: Path, configuration: str,
                           output: Path) -> list[str]:
    return [
        dotnet, "publish", str(project), "--no-restore", "--configuration", configuration,
        "--runtime", "linux-x64", "--self-contained", "true",
        "--output", str(output), "/p:UseAppHost=true", "/p:PublishSingleFile=false",
        "/p:PublishTrimmed=false", "/p:DebugType=None", "/p:DebugSymbols=false",
        "/p:ContinuousIntegrationBuild=true", "/p:RestorePackagesWithLockFile=true",
        "/p:RestoreLockedMode=true",
    ]


def producer_image_sha256(files: list[dict[str, object]], source_snapshot_sha256: str) -> str:
    if not valid_sha256(source_snapshot_sha256):
        raise RuntimeError("producer image source snapshot SHA is malformed")
    rows = sorted(files, key=lambda row: str(row["path"]).encode("utf-8"))
    if not rows or not any(row.get("path") == "CircuitWeave.Cli" for row in rows):
        raise RuntimeError("producer image inventory is missing the CircuitWeave.Cli apphost")
    inventory = "\n".join(f"{row['path']}\t{row['bytes']}\t{row['sha256']}" for row in rows)
    payload = ("circuitweave-csharp-hls-producer-image/v1\n" +
               source_snapshot_sha256.upper() + "\n" + inventory + "\n")
    return sha256(payload.encode("utf-8"))


def source_snapshot(repo: Path) -> tuple[str, str]:
    head = subprocess.run(["git", "rev-parse", "HEAD"], cwd=repo, check=True,
                          stdout=subprocess.PIPE, text=True).stdout.strip()
    paths = subprocess.run(["git", "ls-files", "--cached", "--others", "--exclude-standard", "-z"],
                           cwd=repo, check=True, stdout=subprocess.PIPE).stdout.split(b"\0")
    rows = []
    for raw in paths:
        if not raw:
            continue
        relative = raw.decode("utf-8", errors="strict").replace("\\", "/")
        path = repo / Path(relative)
        info = path.lstat()
        if not stat.S_ISREG(info.st_mode):
            raise RuntimeError(f"source snapshot contains a non-regular input: {relative}")
        data = path.read_bytes()
        mode = stat.S_IMODE(info.st_mode) & 0o111
        rows.append((relative, len(data), sha256(data), mode))
    rows.sort(key=lambda row: row[0].encode("utf-8"))
    manifest = "circuitweave-csharp-hls-source-snapshot/v1\n" + "".join(
        f"{path}\t{length}\t{digest}\t{mode:o}\n" for path, length, digest, mode in rows)
    return head, sha256(manifest.encode("utf-8"))


def sdk_tree_identity(root: Path) -> tuple[str, int, int]:
    rows = []
    total = 0
    resolved_root = root.resolve(strict=True)
    if not resolved_root.is_dir():
        raise RuntimeError("selected .NET SDK directory is not a directory")
    for current, directories, names in os.walk(resolved_root, followlinks=False):
        current_path = Path(current)
        for name in directories:
            if (current_path / name).is_symlink():
                raise RuntimeError("selected .NET SDK contains a directory symlink")
        for name in names:
            path = current_path / name
            is_link = path.is_symlink()
            resolved = path.resolve(strict=True)
            try:
                resolved_relative = resolved.relative_to(resolved_root).as_posix()
            except ValueError as error:
                raise RuntimeError("selected .NET SDK contains an escaping file link") from error
            if (resolved_relative.startswith("/") or "\\" in resolved_relative or
                    any(part in ("", ".", "..") for part in resolved_relative.split("/"))):
                raise RuntimeError("selected .NET SDK contains a non-normalized file-link target")
            info = resolved.stat()
            if not stat.S_ISREG(info.st_mode):
                raise RuntimeError("selected .NET SDK contains a non-regular file")
            data = resolved.read_bytes()
            after = resolved.stat()
            if (len(data) != info.st_size or (info.st_size, info.st_mtime_ns, info.st_ino) !=
                    (after.st_size, after.st_mtime_ns, after.st_ino) or
                    (is_link and path.resolve(strict=True) != resolved)):
                raise RuntimeError("selected .NET SDK changed while hashing")
            relative = path.relative_to(resolved_root).as_posix()
            row = {"path": relative, "kind": "symlink" if is_link else "file",
                   "bytes": len(data), "sha256": sha256(data),
                   "executable": bool(info.st_mode & 0o111)}
            if is_link:
                row["linkTarget"] = resolved_relative
            rows.append(row)
            total += len(data)
            if len(rows) > MAX_SDK_FILES or total > MAX_SDK_TOTAL_BYTES:
                raise RuntimeError("selected .NET SDK tree exceeds identity bounds")
    rows.sort(key=lambda row: row["path"].encode("utf-8"))
    canonical = json.dumps(rows, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
    return sha256(b"circuitweave-csharp-hls-sdk-tree/v1\n" + canonical), len(rows), total


def _read_capture_binding(bundle: Path, selected_sdk_root: Path,
                          expected_lock_sha256: str) -> dict[str, object]:
    """Validate the v3 capture bundle and bind its receipt, manifest and SDK subtree."""
    if not bundle.is_absolute() or not bundle.is_dir() or bundle.is_symlink():
        raise RuntimeError("--capture-runtime-bundle must name an existing absolute non-linked bundle directory")
    lock_path = bundle / CAPTURE_LOCK_NAME
    receipt_path = bundle / CAPTURE_RECEIPT_NAME
    if lock_path.is_symlink() or receipt_path.is_symlink():
        raise RuntimeError("capture runtime lock and acquisition receipt must be regular files")
    lock_bytes = lock_path.read_bytes()
    if len(lock_bytes) > 4 * 1024 * 1024:
        raise RuntimeError("capture runtime lock exceeds 4 MiB")
    actual_lock_sha256 = sha256(lock_bytes)
    if not valid_sha256(expected_lock_sha256) or actual_lock_sha256 != expected_lock_sha256:
        raise RuntimeError("capture runtime lock SHA differs from the external pin")

    def unique_object(pairs):
        result = {}
        for key, value in pairs:
            if key in result:
                raise RuntimeError("capture runtime JSON contains a duplicate property")
            result[key] = value
        return result

    lock = json.loads(lock_bytes.decode("utf-8"), object_pairs_hook=unique_object)
    lock_fields = {"schema", "runtime", "rid", "sdkVersion", "referencePacks", "acquisition",
                   "fileCount", "totalBytes", "files"}
    if (not isinstance(lock, dict) or set(lock) != lock_fields or
            lock.get("schema") != "circuitweave.csharp-hls-capture-runtime-lock/v3" or
            lock.get("runtime") != "dotnet-sdk-msbuild-reference-packs" or
            lock.get("rid") != "linux-x64" or lock.get("sdkVersion") != SDK_VERSION):
        raise RuntimeError("capture runtime lock must be exact capture-runtime v3")
    acquisition = lock.get("acquisition")
    acquisition_fields = {"schema", "receiptFile", "receiptSha256", "manifestSha256", "treeSha256",
                          "fileCount", "totalBytes"}
    if (not isinstance(acquisition, dict) or set(acquisition) != acquisition_fields or
            acquisition.get("schema") != "circuitweave.csharp-hls-capture-runtime-acquisition/v2" or
            acquisition.get("receiptFile") != CAPTURE_RECEIPT_NAME or
            any(not valid_sha256(acquisition.get(key))
                for key in ("receiptSha256", "manifestSha256", "treeSha256")) or
            type(acquisition.get("fileCount")) is not int or
            not 1 <= acquisition["fileCount"] <= 20_000 or
            type(acquisition.get("totalBytes")) is not int or
            not 1 <= acquisition["totalBytes"] <= 4 * 1024 * 1024 * 1024):
        raise RuntimeError("capture runtime lock has an unsupported acquisition binding")
    expected_reference_packs = [
        {"targetFramework": "net10.0", "version": "10.0.15",
         "path": "packs/Microsoft.NETCore.App.Ref/10.0.15/ref/net10.0"},
        {"targetFramework": "net11.0", "version": "11.0.0",
         "path": "packs/Microsoft.NETCore.App.Ref/11.0.0/ref/net11.0"},
    ]
    if lock.get("referencePacks") != expected_reference_packs:
        raise RuntimeError("capture runtime reference-pack pins are unsupported")

    manifest_bytes = SDK_MANIFEST.read_bytes()
    manifest = json.loads(manifest_bytes.decode("utf-8"))
    manifest_sha = sha256(manifest_bytes)
    receipt_bytes = receipt_path.read_bytes()
    receipt_sha = sha256(receipt_bytes)
    if receipt_sha != acquisition.get("receiptSha256"):
        raise RuntimeError("capture runtime acquisition receipt SHA differs from its lock")
    receipt = json.loads(receipt_bytes.decode("utf-8"), object_pairs_hook=unique_object)
    receipt_fields = {"schema", "manifestSha256", "treeSha256", "fileCount", "totalBytes", "archives"}
    if not isinstance(receipt, dict) or set(receipt) != receipt_fields or receipt.get("schema") != acquisition["schema"]:
        raise RuntimeError("capture acquisition receipt has an unsupported exact schema")
    if (manifest_sha != acquisition.get("manifestSha256") or receipt.get("manifestSha256") != manifest_sha):
        raise RuntimeError("capture acquisition receipt is not bound to the current pinned SDK manifest")
    if receipt.get("treeSha256") != acquisition.get("treeSha256"):
        raise RuntimeError("capture receipt tree SHA differs from the capture lock")

    archives = manifest.get("archives") if isinstance(manifest, dict) else None
    actual_archives = receipt.get("archives")
    if not isinstance(actual_archives, list) or not isinstance(archives, list) or len(actual_archives) != len(archives):
        raise RuntimeError("capture receipt archive closure differs from the pinned SDK manifest")
    for actual, expected in zip(actual_archives, archives):
        if (not isinstance(actual, dict) or set(actual) != {"fileName", "sha512", "memberCount", "expandedBytes"} or
                actual.get("fileName") != expected.get("fileName") or
                actual.get("sha512") != expected.get("sha512") or
                type(actual.get("memberCount")) is not int or actual["memberCount"] < 0 or
                type(actual.get("expandedBytes")) is not int or actual["expandedBytes"] < 0):
            raise RuntimeError("capture receipt archive row differs from the pinned SDK manifest")

    rows = lock.get("files")
    if not isinstance(rows, list) or not rows or len(rows) > 20_000:
        raise RuntimeError("capture runtime lock file inventory is malformed or out of bounds")
    if (type(lock.get("fileCount")) is not int or lock["fileCount"] != len(rows) or
            type(lock.get("totalBytes")) is not int or not 1 <= lock["totalBytes"] <= 4 * 1024 * 1024 * 1024):
        raise RuntimeError("capture runtime lock file count differs from inventory")
    seen = set()
    total = 0
    sdk_rows = []
    root = bundle / "dotnet"
    if root.is_symlink() or not root.is_dir():
        raise RuntimeError("capture runtime dotnet root must be a regular directory")
    actual_paths = set()
    for current, directories, names in os.walk(root, followlinks=False):
        current_path = Path(current)
        if any((current_path / name).is_symlink() for name in directories):
            raise RuntimeError("capture runtime contains a directory symlink")
        for name in names:
            path = current_path / name
            if path.is_symlink() or not stat.S_ISREG(path.lstat().st_mode):
                raise RuntimeError("capture runtime contains a non-regular file")
            actual_paths.add(path.relative_to(root).as_posix())
    for row in rows:
        if (not isinstance(row, dict) or set(row) != {"path", "bytes", "sha256", "executable"} or
                not isinstance(row.get("path"), str) or not valid_sha256(row.get("sha256")) or
                type(row.get("bytes")) is not int or not 0 <= row["bytes"] <= 512 * 1024 * 1024 or
                type(row.get("executable")) is not bool):
            raise RuntimeError("capture runtime lock contains a malformed file row")
        relative = row["path"]
        path_parts = relative.split("/")
        if (relative in seen or relative.startswith("/") or "\\" in relative or not relative.isascii() or
                any(char not in "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789._+/-" for char in relative) or
                any(part in ("", ".", "..") for part in path_parts)):
            raise RuntimeError("capture runtime lock contains a duplicate or unsafe relative path")
        seen.add(relative)
        path = root.joinpath(*path_parts)
        info = path.lstat()
        if not stat.S_ISREG(info.st_mode) or info.st_size != row["bytes"]:
            raise RuntimeError("capture runtime bytes differ from the lock inventory")
        data = path.read_bytes()
        if sha256(data) != row["sha256"] or bool(info.st_mode & 0o111) != row["executable"]:
            raise RuntimeError("capture runtime file SHA or executable bit differs from lock")
        total += len(data)
        if relative.startswith(f"sdk/{SDK_VERSION}/"):
            sdk_rows.append({"path": relative[len(f"sdk/{SDK_VERSION}/"):], "kind": "file",
                             "bytes": len(data), "sha256": row["sha256"],
                             "executable": row["executable"]})
    if actual_paths != seen or total != lock["totalBytes"]:
        raise RuntimeError("capture runtime lock does not close over the complete bundle tree")
    sorted_rows = sorted(rows, key=lambda row: row["path"].encode("utf-8"))
    capture_tree_sha = sha256(json.dumps(sorted_rows, ensure_ascii=False,
        separators=(",", ":")).encode("utf-8"))
    if capture_tree_sha != acquisition.get("treeSha256"):
        raise RuntimeError("capture runtime lock file rows differ from the acquisition tree SHA")
    if (type(acquisition.get("fileCount")) is not int or acquisition["fileCount"] != len(rows) or
            type(acquisition.get("totalBytes")) is not int or acquisition["totalBytes"] != total or
            receipt.get("fileCount") != len(rows) or receipt.get("totalBytes") != total):
        raise RuntimeError("capture runtime receipt counts differ from the locked tree")
    sdk_rows.sort(key=lambda row: row["path"].encode("utf-8"))
    if not sdk_rows:
        raise RuntimeError("capture runtime lock does not contain the pinned SDK subtree")
    canonical_sdk = json.dumps(sdk_rows, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
    captured_sdk_sha = sha256(b"circuitweave-csharp-hls-sdk-tree/v1\n" + canonical_sdk)
    actual_sdk_sha, actual_sdk_count, actual_sdk_total = sdk_tree_identity(selected_sdk_root)
    if (captured_sdk_sha != actual_sdk_sha or len(sdk_rows) != actual_sdk_count or
            sum(row["bytes"] for row in sdk_rows) != actual_sdk_total):
        raise RuntimeError("selected Core build SDK differs from the capture runtime's pinned SDK subtree")
    return {
        "lockSha256": actual_lock_sha256, "receiptSha256": receipt_sha,
        "manifestSha256": manifest_sha, "treeSha256": acquisition["treeSha256"],
        "fileCount": len(rows), "totalBytes": total,
    }


def build_toolchain(repo: Path, dotnet: str, capture_runtime_bundle: Path | None = None,
                    capture_runtime_lock_sha256: str | None = None) -> dict[str, object]:
    """Observe the SDK through its invariant version command and bind the repository pins."""
    global_json_path = repo / "global.json"
    global_bytes = global_json_path.read_bytes()
    global_doc = json.loads(global_bytes.decode("utf-8"))
    pinned_version = global_doc.get("sdk", {}).get("version") if isinstance(global_doc, dict) else None
    if pinned_version != SDK_VERSION:
        raise RuntimeError(f"Core global.json must pin SDK {SDK_VERSION}")
    dotnet_command = shutil.which(dotnet) or dotnet
    dotnet_path = Path(dotnet_command).resolve(strict=True)
    result = subprocess.run([str(dotnet_path), "--version"], cwd=repo, check=True,
                            stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)
    # dotnet --version is a single invariant numeric value, unlike localized `dotnet --info`.
    actual_version = result.stdout[:-1] if result.stdout.endswith("\n") else result.stdout
    if actual_version != SDK_VERSION or result.stdout not in (SDK_VERSION, SDK_VERSION + "\n"):
        raise RuntimeError(f"selected .NET SDK is not the pinned {SDK_VERSION}")
    sdk_root = dotnet_path.parent / "sdk" / actual_version
    sdk_tree_sha, sdk_file_count, sdk_total_bytes = sdk_tree_identity(sdk_root)
    manifest_bytes = SDK_MANIFEST.read_bytes()
    manifest = json.loads(manifest_bytes.decode("utf-8"))
    archives = manifest.get("archives") if isinstance(manifest, dict) else None
    archive = next((row for row in archives or []
                    if row.get("fileName") == f"dotnet-sdk-{SDK_VERSION}-linux-x64.tar.gz"), None)
    if not isinstance(archive, dict) or not isinstance(archive.get("sha512"), str):
        raise RuntimeError("pinned Linux .NET SDK archive identity is missing from the capture input manifest")
    toolchain = {
        "schema": "circuitweave.csharp-hls-build-toolchain/v1",
        "sdkVersion": actual_version,
        "sdkTreeSha256": sdk_tree_sha,
        "sdkFileCount": sdk_file_count,
        "sdkTotalBytes": sdk_total_bytes,
        "sdkArchiveSha512Expected": archive["sha512"],
        "acquisitionManifestSha256Expected": sha256(manifest_bytes),
        "globalJsonSha256": sha256(global_bytes),
        "publishProfile": PUBLISH_PROFILE,
    }
    if capture_runtime_bundle is None and capture_runtime_lock_sha256 is not None:
        raise RuntimeError("--capture-runtime-lock-sha256 requires --capture-runtime-bundle")
    if capture_runtime_bundle is None:
        return toolchain
    if capture_runtime_lock_sha256 is None:
        raise RuntimeError("v3 runtime publication requires an external capture runtime lock SHA-256 pin")
    toolchain["captureAcquisition"] = _read_capture_binding(
        capture_runtime_bundle, sdk_root, capture_runtime_lock_sha256)
    toolchain["schema"] = "circuitweave.csharp-hls-build-toolchain/v2"
    return toolchain


def write_new(path: Path, data: bytes) -> None:
    with path.open("xb") as stream:
        stream.write(data)
        stream.flush()
        os.fsync(stream.fileno())


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repo", type=Path, default=Path(__file__).resolve().parents[2])
    parser.add_argument("--bundle-dir", required=True, type=Path,
                        help="new absolute output directory, outside the source repository")
    parser.add_argument("--configuration", choices=("Release",), default="Release")
    parser.add_argument("--dotnet", default="dotnet")
    parser.add_argument("--capture-runtime-bundle", type=Path,
                        help="capture runtime v3 bundle whose acquisition closure must match the selected SDK")
    parser.add_argument("--capture-runtime-lock-sha256",
                        help="external SHA-256 pin for csharp-hls-capture-runtime-lock.json; required with --capture-runtime-bundle")
    args = parser.parse_args()

    try:
        repo = args.repo.resolve(strict=True)
        if not (repo / ".git").exists() or not (repo / "src/CircuitWeave.Cli/CircuitWeave.Cli.csproj").is_file():
            raise RuntimeError("--repo must be the Core git checkout containing CircuitWeave.Cli.csproj")
        if not args.bundle_dir.is_absolute():
            raise RuntimeError("--bundle-dir must be absolute")
        parent = args.bundle_dir.parent.resolve(strict=True)
        destination = parent / args.bundle_dir.name
        if destination.exists() or destination == repo or repo in destination.parents or destination in repo.parents:
            raise RuntimeError("bundle output must be a new directory outside the Core source checkout")
        if destination.name in ("", ".", ".."):
            raise RuntimeError("bundle directory must name a leaf directory")

        toolchain = build_toolchain(repo, args.dotnet, args.capture_runtime_bundle,
                                    args.capture_runtime_lock_sha256)
        project = repo / "src/CircuitWeave.Cli/CircuitWeave.Cli.csproj"
        locked_project_closure(repo, args.dotnet, project)
        source_head, source_snapshot_sha256 = source_snapshot(repo)
        with tempfile.TemporaryDirectory(prefix="cw-csharp-hls-publish-", dir=parent) as temporary:
            stage = Path(temporary)
            runtime = stage / "runtime"
            subprocess.run(locked_publish_command(args.dotnet, project, args.configuration, runtime),
                           cwd=repo, check=True)

            # The root-only generator route is invoked from the separately pinned WSL
            # driver root. Keep every Python entrypoint in this locked package so a
            # deployment never falls back to helpers from a dirty source checkout.
            helper_paths = (
                "tools/linux/run-csharp-hls-generator-route.py",
                "tools/linux/run-csharp-hls-generator-observe.py",
                "tools/linux/issue-cgroup-v2-host-attestation.py",
                "tools/linux/csharp-hls-guest-peer.py",
            )
            for relative in helper_paths:
                source = repo / relative
                if not source.is_file() or source.is_symlink():
                    raise RuntimeError(f"required pinned generator helper is missing or linked: {relative}")
                target = runtime / relative
                target.parent.mkdir(parents=True, exist_ok=True)
                write_new(target, source.read_bytes())

            after_head, after_snapshot = source_snapshot(repo)
            if (after_head, after_snapshot) != (source_head, source_snapshot_sha256):
                raise RuntimeError("Core source snapshot changed while the Linux runtime was being published")
            if build_toolchain(repo, args.dotnet, args.capture_runtime_bundle,
                               args.capture_runtime_lock_sha256) != toolchain:
                raise RuntimeError("selected .NET SDK changed while the Linux runtime was being published")
            if not (runtime / "CircuitWeave.Cli").is_file():
                raise RuntimeError("self-contained publish did not produce the locked CircuitWeave.Cli apphost")

            files = []
            total = 0
            for current, directories, names in os.walk(runtime, followlinks=False):
                directories.sort()
                names.sort()
                current_path = Path(current)
                for directory in directories:
                    if (current_path / directory).is_symlink():
                        raise RuntimeError(f"publish output contains an unsupported directory symlink: {current_path / directory}")
                for name in names:
                    path = current_path / name
                    info = path.lstat()
                    if not stat.S_ISREG(info.st_mode):
                        raise RuntimeError(f"publish output contains a non-regular file: {path}")
                    length = info.st_size
                    if length < 1 or length > MAX_FILE_BYTES:
                        raise RuntimeError(f"published file size is outside the Studio lock bound: {path}")
                    digest = sha256(path.read_bytes())
                    relative = path.relative_to(runtime).as_posix()
                    files.append({"path": relative, "bytes": length, "sha256": digest})
                    total += length
                    if len(files) > MAX_FILES or total > MAX_TOTAL_BYTES:
                        raise RuntimeError("published runtime exceeds Studio file-count or aggregate-size bounds")
            files.sort(key=lambda row: row["path"].encode("utf-8"))
            producer_image = producer_image_sha256(files, source_snapshot_sha256)
            lock = {
                "schema": LOCK_SCHEMA_V4 if args.capture_runtime_bundle is not None else LOCK_SCHEMA,
                "producer": "CircuitWeave.Cli csharp-hls",
                "rid": "linux-x64",
                "selfContained": True,
                "sourceHead": source_head,
                "sourceSnapshotSha256": source_snapshot_sha256,
                "buildToolchain": toolchain,
                "fileCount": len(files),
                "totalBytes": total,
                "files": files,
            }
            if args.capture_runtime_bundle is not None:
                lock["producerImageSha256"] = producer_image
            lock_bytes = (json.dumps(lock, ensure_ascii=False, separators=(",", ":")) + "\n").encode("utf-8")
            lock_path = stage / "csharp-hls-runtime-lock.json"
            write_new(lock_path, lock_bytes)
            os.replace(stage, destination)
            print(json.dumps({
                "status": "Published",
                "runtimeDirectory": str(destination / "runtime"),
                "lockFilePath": str(destination / "csharp-hls-runtime-lock.json"),
                "lockFileSha256": sha256(lock_bytes),
                "sourceHead": source_head,
                "sourceSnapshotSha256": source_snapshot_sha256,
                "fileCount": len(files),
                "totalBytes": total,
                **({"producerImageSha256": producer_image} if args.capture_runtime_bundle is not None else {}),
            }, separators=(",", ":")))
        return 0
    except (OSError, subprocess.CalledProcessError, RuntimeError, UnicodeError) as error:
        print(json.dumps({"status": "Refused", "code": "CWHLS4001", "message": str(error)}, separators=(",", ":")),
              file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
