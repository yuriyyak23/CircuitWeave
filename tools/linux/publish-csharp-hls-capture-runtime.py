#!/usr/bin/env python3
"""Package a pinned Linux .NET SDK/MSBuild and the reference packs used by capture-project."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import stat
import sys
import tempfile


LOCK_SCHEMA = "circuitweave.csharp-hls-capture-runtime-lock/v3"
ACQUISITION_RECEIPT_NAME = "csharp-hls-capture-runtime-acquisition-receipt.json"
SDK_VERSION = "11.0.100"
REFERENCE_PACKS = {
    "net10.0": "10.0.15",
    "net11.0": "11.0.0",
}
MAX_FILES = 20000
MAX_FILE_BYTES = 512 * 1024 * 1024
MAX_TOTAL_BYTES = 4 * 1024 * 1024 * 1024


def sha256(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def write_new(path: Path, data: bytes) -> None:
    with path.open("xb") as stream:
        stream.write(data)
        stream.flush()
        os.fsync(stream.fileno())


def validate_source_links(source: Path) -> None:
    """Allow only internal file aliases and flatten them in the published bundle."""
    for current, directories, names in os.walk(source, followlinks=False):
        current_path = Path(current)
        for name in directories:
            path = current_path / name
            if path.is_symlink():
                raise RuntimeError(f"capture SDK contains an unsupported directory symlink: {path}")
        for name in names:
            path = current_path / name
            if not path.is_symlink():
                continue
            try:
                resolved = path.resolve(strict=True)
                resolved.relative_to(source)
            except (OSError, RuntimeError, ValueError) as error:
                raise RuntimeError(f"capture SDK symlink is broken or escapes its root: {path}") from error
            if not resolved.is_file():
                raise RuntimeError(f"capture SDK file symlink does not resolve to a regular file: {path}")


def lock_file_entry(path: Path, relative: str) -> dict[str, object]:
    info = path.lstat()
    if not stat.S_ISREG(info.st_mode):
        raise RuntimeError(f"capture SDK contains a non-regular file: {path}")
    if info.st_size > MAX_FILE_BYTES:
        raise RuntimeError(f"capture SDK file size exceeds the lock bound: {path}")
    data = path.read_bytes()
    if len(data) != info.st_size:
        raise RuntimeError(f"capture SDK file changed while being hashed: {path}")
    return {"path": relative, "bytes": info.st_size, "sha256": sha256(data),
            "executable": bool(info.st_mode & 0o111)}


def acquisition_tree_identity(source: Path) -> tuple[str, int, int]:
    rows = []
    total = 0
    for current, directories, names in os.walk(source, followlinks=False):
        current_path = Path(current)
        if any((current_path / name).is_symlink() for name in directories):
            raise RuntimeError("capture SDK contains a directory symlink")
        for name in names:
            path = current_path / name
            resolved = path.resolve(strict=True)
            resolved.relative_to(source)
            relative = path.relative_to(source).as_posix()
            if not relative.isascii() or any(part in ("", ".", "..") for part in relative.split("/")):
                raise RuntimeError("capture SDK path is outside the portable lock path grammar")
            row = lock_file_entry(resolved, relative)
            rows.append(row)
            total += int(row["bytes"])
            if len(rows) > MAX_FILES or total > MAX_TOTAL_BYTES:
                raise RuntimeError("capture SDK exceeds the acquisition tree identity bounds")
    rows.sort(key=lambda row: str(row["path"]).encode("utf-8"))
    canonical = json.dumps(rows, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
    return sha256(canonical), len(rows), total


def read_acquisition_receipt(path: Path, source: Path) -> tuple[dict[str, object], str]:
    if not path.is_absolute() or not path.is_file() or path.is_symlink():
        raise RuntimeError("--acquisition-receipt must name an existing absolute regular file")
    data = path.read_bytes()
    if len(data) > 1024 * 1024:
        raise RuntimeError("acquisition receipt exceeds 1 MiB")
    def object_without_duplicates(pairs):
        result = {}
        for key, value in pairs:
            if key in result:
                raise RuntimeError("acquisition receipt contains a duplicate JSON property")
            result[key] = value
        return result
    receipt = json.loads(data, object_pairs_hook=object_without_duplicates)
    expected_keys = {"schema", "manifestSha256", "treeSha256", "fileCount", "totalBytes", "archives"}
    if not isinstance(receipt, dict) or set(receipt) != expected_keys or receipt.get("schema") != "circuitweave.csharp-hls-capture-runtime-acquisition/v2":
        raise RuntimeError("acquisition receipt schema is unsupported")
    manifest_path = Path(__file__).resolve().parent / "pins" / "csharp-hls-capture-runtime-inputs.v1.json"
    manifest_bytes = manifest_path.read_bytes()
    manifest = json.loads(manifest_bytes)
    manifest_sha = sha256(manifest_bytes)
    if receipt.get("manifestSha256") != manifest_sha:
        raise RuntimeError("acquisition receipt does not match the pinned archive manifest")
    if (not isinstance(receipt.get("treeSha256"), str) or
            len(receipt["treeSha256"]) != 64 or
            any(char not in "0123456789abcdef" for char in receipt["treeSha256"]) or
            type(receipt.get("fileCount")) is not int or type(receipt.get("totalBytes")) is not int):
        raise RuntimeError("acquisition receipt tree identity is malformed")
    archives = receipt.get("archives")
    if not isinstance(archives, list) or len(archives) != len(manifest["archives"]):
        raise RuntimeError("acquisition receipt archive closure does not match the pinned manifest")
    for actual, pinned in zip(archives, manifest["archives"]):
        if (not isinstance(actual, dict) or set(actual) != {"fileName", "sha512", "memberCount", "expandedBytes"} or
                actual.get("fileName") != pinned["fileName"] or actual.get("sha512") != pinned["sha512"] or
                type(actual.get("memberCount")) is not int or actual["memberCount"] < 0 or
                type(actual.get("expandedBytes")) is not int or actual["expandedBytes"] < 0):
            raise RuntimeError("acquisition receipt archive entry differs from the pinned archive manifest")
    tree_sha, count, total = acquisition_tree_identity(source)
    if (receipt.get("treeSha256") != tree_sha or receipt.get("fileCount") != count or
            receipt.get("totalBytes") != total):
        raise RuntimeError("acquisition receipt tree identity differs from the selected SDK root")
    return receipt, sha256(data)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dotnet-root", required=True, type=Path,
                        help="absolute Linux .NET installation containing the pinned SDK and packs")
    parser.add_argument("--bundle-dir", required=True, type=Path,
                        help="new absolute output directory outside the Core checkout and input root")
    parser.add_argument("--acquisition-receipt", required=True, type=Path,
                        help="receipt emitted by acquire-csharp-hls-capture-runtime.py for this exact SDK tree")
    args = parser.parse_args()

    try:
        source = args.dotnet_root.resolve(strict=True)
        if not source.is_dir() or not args.dotnet_root.is_absolute():
            raise RuntimeError("--dotnet-root must be an existing absolute directory")
        if not (source / "dotnet").is_file():
            raise RuntimeError("capture runtime must contain the Linux dotnet muxer")
        acquisition, acquisition_receipt_sha = read_acquisition_receipt(args.acquisition_receipt, source)
        validate_source_links(source)
        with (source / "dotnet").open("rb") as muxer:
            elf_header = muxer.read(20)
        if len(elf_header) != 20 or elf_header[:4] != b"\x7fELF" or int.from_bytes(elf_header[18:20], "little") != 62:
            raise RuntimeError("capture runtime dotnet muxer must be a Linux x86_64 ELF executable")
        sdk = source / "sdk" / SDK_VERSION
        if not (sdk / "MSBuild.dll").is_file() or not (sdk / "Sdks").is_dir():
            raise RuntimeError(f"capture runtime must contain SDK/MSBuild {SDK_VERSION}")
        for tfm, version in REFERENCE_PACKS.items():
            reference_pack = source / "packs" / "Microsoft.NETCore.App.Ref" / version / "ref" / tfm
            if not reference_pack.is_dir() or not any(reference_pack.glob("*.dll")):
                raise RuntimeError(f"capture runtime is missing the pinned {tfm}/{version} reference pack")

        if not args.bundle_dir.is_absolute():
            raise RuntimeError("--bundle-dir must be absolute")
        parent = args.bundle_dir.parent.resolve(strict=True)
        destination = parent / args.bundle_dir.name
        if destination.exists() or destination == source or source in destination.parents or destination in source.parents:
            raise RuntimeError("bundle output must be new and outside the input SDK root")
        repo = Path(__file__).resolve().parents[2]
        if destination == repo or repo in destination.parents or destination in repo.parents:
            raise RuntimeError("bundle output must be outside the Core checkout")

        with tempfile.TemporaryDirectory(prefix="cw-csharp-hls-capture-runtime-", dir=parent) as temporary:
            stage = Path(temporary)
            dotnet = stage / "dotnet"
            # SDK archives use internal file symlinks for localized resources.
            # Flatten them so the locked output contains no links or ambient targets.
            shutil.copytree(source, dotnet, symlinks=False)
            files = []
            total = 0
            for current, directories, names in os.walk(dotnet, followlinks=False):
                directories.sort()
                names.sort()
                current_path = Path(current)
                for directory in directories:
                    if (current_path / directory).is_symlink():
                        raise RuntimeError(f"capture SDK contains a directory symlink: {current_path / directory}")
                for name in names:
                    path = current_path / name
                    relative = path.relative_to(dotnet).as_posix()
                    entry = lock_file_entry(path, relative)
                    files.append(entry)
                    total += int(entry["bytes"])
                    if len(files) > MAX_FILES or total > MAX_TOTAL_BYTES:
                        raise RuntimeError("capture SDK exceeds the lock file-count or aggregate-size bound")
            files.sort(key=lambda row: row["path"].encode("utf-8"))
            staged_tree = sha256(json.dumps(files, ensure_ascii=False,
                separators=(",", ":")).encode("utf-8"))
            if (staged_tree != acquisition["treeSha256"] or len(files) != acquisition["fileCount"] or
                    total != acquisition["totalBytes"]):
                raise RuntimeError("staged capture runtime differs from the verified acquisition tree")
            lock = {
                "schema": LOCK_SCHEMA,
                "runtime": "dotnet-sdk-msbuild-reference-packs",
                "rid": "linux-x64",
                "sdkVersion": SDK_VERSION,
                "referencePacks": [
                    {"targetFramework": tfm, "version": version,
                     "path": f"packs/Microsoft.NETCore.App.Ref/{version}/ref/{tfm}"}
                    for tfm, version in REFERENCE_PACKS.items()
                ],
                "acquisition": {
                    "schema": acquisition["schema"],
                    "receiptFile": ACQUISITION_RECEIPT_NAME,
                    "receiptSha256": acquisition_receipt_sha,
                    "manifestSha256": acquisition["manifestSha256"],
                    "treeSha256": acquisition["treeSha256"],
                    "fileCount": acquisition["fileCount"],
                    "totalBytes": acquisition["totalBytes"],
                },
                "fileCount": len(files),
                "totalBytes": total,
                "files": files,
            }
            lock_bytes = (json.dumps(lock, ensure_ascii=False, separators=(",", ":")) + "\n").encode()
            write_new(stage / ACQUISITION_RECEIPT_NAME, args.acquisition_receipt.read_bytes())
            lock_path = stage / "csharp-hls-capture-runtime-lock.json"
            write_new(lock_path, lock_bytes)
            os.replace(stage, destination)
            print(json.dumps({
                "status": "Published",
                "dotnetRoot": str(destination / "dotnet"),
                "lockFilePath": str(destination / lock_path.name),
                "lockFileSha256": sha256(lock_bytes),
                "sdkVersion": SDK_VERSION,
                "acquisitionReceiptSha256": acquisition_receipt_sha,
                "fileCount": len(files),
                "totalBytes": total,
            }, separators=(",", ":")))
        return 0
    except (OSError, RuntimeError, UnicodeError, ValueError) as error:
        print(json.dumps({"status": "Refused", "code": "CWHLS4002", "message": str(error)},
                         separators=(",", ":")), file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
