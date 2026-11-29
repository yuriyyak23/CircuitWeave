#!/usr/bin/env python3
"""Acquire the exact Linux SDK archives used by the C# HLS capture runtime."""

import argparse
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import shutil
import tarfile
import tempfile
import urllib.request


MANIFEST = Path(__file__).resolve().parent / "pins" / "csharp-hls-capture-runtime-inputs.v1.json"
MAX_ARCHIVE_BYTES = 1_500_000_000
MAX_UNPACKED_BYTES = 4 * 1024 * 1024 * 1024
MAX_MEMBERS = 30_000


def digest(path: Path) -> str:
    value = hashlib.sha512()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            value.update(chunk)
    return value.hexdigest()


def tree_identity(root: Path) -> tuple[str, int, int]:
    """Hash the exact relocatable file closure, flattening only internal file symlinks."""
    rows = []
    total = 0
    for current, directories, names in os.walk(root, followlinks=False):
        current_path = Path(current)
        for name in directories:
            if (current_path / name).is_symlink():
                raise RuntimeError("acquired SDK contains a directory symlink")
        for name in names:
            path = current_path / name
            resolved = path.resolve(strict=True)
            resolved.relative_to(root.resolve())
            if not resolved.is_file():
                raise RuntimeError("acquired SDK contains a non-file entry")
            info = resolved.stat()
            data = resolved.read_bytes()
            if len(data) != info.st_size:
                raise RuntimeError("acquired SDK file changed while computing tree identity")
            relative = path.relative_to(root).as_posix()
            if not relative.isascii() or any(part in ("", ".", "..") for part in relative.split("/")):
                raise RuntimeError("acquired SDK path is outside the portable lock path grammar")
            rows.append({"path": relative, "bytes": len(data),
                         "sha256": hashlib.sha256(data).hexdigest(),
                         "executable": bool(info.st_mode & 0o111)})
            total += len(data)
            if len(rows) > MAX_MEMBERS or total > MAX_UNPACKED_BYTES:
                raise RuntimeError("acquired SDK tree exceeds its file or byte bound")
    rows.sort(key=lambda row: row["path"].encode("utf-8"))
    canonical = json.dumps(rows, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
    return hashlib.sha256(canonical).hexdigest(), len(rows), total


def safe_extract(archive: Path, destination: Path, prefix: str) -> tuple[int, int]:
    """Extract regular files and directories only; reject links and special files."""
    count = total = 0
    links = []
    root = destination.resolve()
    with tarfile.open(archive, "r:gz") as tar:
        members = tar.getmembers()
        if len(members) > MAX_MEMBERS:
            raise RuntimeError("archive member count exceeds acquisition bound")
        for member in members:
            name = member.name[2:] if member.name.startswith("./") else member.name
            if name in ("", ".") and member.isdir():
                continue
            if prefix and not (name == prefix or name.startswith(prefix + "/")):
                continue
            rel = PurePosixPath(name)
            if rel.is_absolute() or not rel.parts or any(part in ("", ".", "..") for part in rel.parts):
                raise RuntimeError(f"unsafe archive path: {member.name!r}")
            target = root.joinpath(*rel.parts)
            if member.isdir():
                target.resolve().relative_to(root)
                target.mkdir(parents=True, exist_ok=True)
                continue
            if member.issym():
                links.append((target, member.linkname))
                continue
            if not member.isfile():
                raise RuntimeError(f"archive contains unsupported hard link or special entry: {member.name!r}")
            if member.size < 0 or member.size > MAX_ARCHIVE_BYTES:
                raise RuntimeError(f"archive member size exceeds bound: {member.name!r}")
            count += 1
            total += member.size
            if count > MAX_MEMBERS or total > MAX_UNPACKED_BYTES:
                raise RuntimeError("archive expanded closure exceeds acquisition bound")
            target.parent.mkdir(parents=True, exist_ok=True)
            target.parent.resolve().relative_to(root)
            source = tar.extractfile(member)
            if source is None:
                raise RuntimeError(f"archive file has no payload: {member.name!r}")
            flags = os.O_WRONLY | os.O_CREAT | os.O_EXCL
            fd = os.open(target, flags, member.mode & 0o777)
            with os.fdopen(fd, "wb") as output, source:
                shutil.copyfileobj(source, output, 1024 * 1024)
            if target.stat().st_size != member.size:
                raise RuntimeError(f"archive member length mismatch: {member.name!r}")
    for target, linkname in links:
        link = PurePosixPath(linkname)
        if link.is_absolute() or not link.parts:
            raise RuntimeError(f"unsafe archive symlink target: {linkname!r}")
        resolved = (target.parent / Path(*link.parts)).resolve(strict=True)
        resolved.relative_to(root)
        if not resolved.is_file():
            raise RuntimeError(f"archive symlink does not point to a regular file: {target}")
        target.parent.resolve().relative_to(root)
        target.symlink_to(os.path.relpath(resolved, target.parent))
    return count, total


def obtain(item: dict, cache: Path, offline: bool) -> Path:
    path = cache / item["fileName"]
    if not path.exists():
        if offline:
            raise RuntimeError(f"offline cache is missing {item['fileName']}")
        fd, temporary_name = tempfile.mkstemp(prefix=f".{item['fileName']}.", suffix=".partial", dir=cache)
        partial = Path(temporary_name)
        request = urllib.request.Request(item["url"], headers={"User-Agent": "CircuitWeave-CaptureRuntime/1"})
        try:
            with os.fdopen(fd, "wb") as output:
                with urllib.request.urlopen(request, timeout=60) as response:
                    length = 0
                    while chunk := response.read(1024 * 1024):
                        length += len(chunk)
                        if length > MAX_ARCHIVE_BYTES:
                            raise RuntimeError("download exceeds archive size bound")
                        output.write(chunk)
                    output.flush()
                    os.fsync(output.fileno())
            if partial.stat().st_size > MAX_ARCHIVE_BYTES:
                raise RuntimeError("archive exceeds size bound")
            actual = digest(partial)
            if actual != item["sha512"]:
                raise RuntimeError(f"SHA-512 mismatch for {item['fileName']}: expected {item['sha512']}, got {actual}")
            partial.replace(path)
        finally:
            partial.unlink(missing_ok=True)
    if path.stat().st_size > MAX_ARCHIVE_BYTES:
        raise RuntimeError(f"archive exceeds size bound: {path}")
    actual = digest(path)
    if actual != item["sha512"]:
        raise RuntimeError(f"SHA-512 mismatch for {item['fileName']}: expected {item['sha512']}, got {actual}")
    return path


def publish_install(stage: Path, dotnet_root: Path, receipt_temp: Path, receipt_path: Path) -> None:
    """Publish the SDK root and receipt; roll back the root if receipt publication fails."""
    published_root = False
    try:
        stage.rename(dotnet_root)
        published_root = True
        os.link(receipt_temp, receipt_path)
    except Exception:
        if published_root:
            shutil.rmtree(dotnet_root)
        raise
    finally:
        receipt_temp.unlink(missing_ok=True)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--cache-dir", required=True, type=Path)
    parser.add_argument("--dotnet-root", required=True, type=Path)
    parser.add_argument("--receipt", required=True, type=Path)
    parser.add_argument("--offline", action="store_true")
    args = parser.parse_args()
    if not args.cache_dir.is_absolute() or not args.dotnet_root.is_absolute() or not args.receipt.is_absolute():
        parser.error("all paths must be absolute")
    pins = json.loads(MANIFEST.read_text(encoding="utf-8"))
    cache = args.cache_dir.resolve()
    cache.mkdir(parents=True, exist_ok=True)
    dotnet_root = args.dotnet_root.parent.resolve() / args.dotnet_root.name
    receipt_path = args.receipt.parent.resolve() / args.receipt.name
    if dotnet_root.exists() or dotnet_root.is_symlink():
        raise RuntimeError("--dotnet-root must name a new directory")
    dotnet_root.parent.mkdir(parents=True, exist_ok=True)
    receipt_path.parent.mkdir(parents=True, exist_ok=True)
    if receipt_path.exists() or receipt_path.is_symlink():
        raise RuntimeError("--receipt must name a new file")
    if dotnet_root.parent.stat().st_dev != receipt_path.parent.stat().st_dev:
        raise RuntimeError("--dotnet-root and --receipt must share a filesystem for rollback-safe publication")
    archives = [obtain(item, cache, args.offline) for item in pins["archives"]]
    with tempfile.TemporaryDirectory(prefix="cw-capture-acquire-", dir=dotnet_root.parent) as stage_name:
        stage_parent = Path(stage_name)
        stage = stage_parent / "dotnet"
        stage.mkdir()
        expanded = []
        for archive, item in zip(archives, pins["archives"]):
            count, size = safe_extract(archive, stage, item["prefix"])
            expanded.append({"fileName": item["fileName"], "sha512": item["sha512"],
                             "memberCount": count, "expandedBytes": size})
        if not (stage / "dotnet").is_file():
            raise RuntimeError("acquired SDK archive did not provide the dotnet muxer")
        tree_sha256, file_count, total_bytes = tree_identity(stage)
        receipt = {"schema": "circuitweave.csharp-hls-capture-runtime-acquisition/v2",
                   "manifestSha256": hashlib.sha256(MANIFEST.read_bytes()).hexdigest(),
                   "treeSha256": tree_sha256,
                   "fileCount": file_count, "totalBytes": total_bytes, "archives": expanded}
        fd, receipt_temp_name = tempfile.mkstemp(prefix=f".{receipt_path.name}.", suffix=".partial",
                                                  dir=receipt_path.parent)
        receipt_temp = Path(receipt_temp_name)
        try:
            with os.fdopen(fd, "w", encoding="utf-8", newline="\n") as stream:
                json.dump(receipt, stream, indent=2, sort_keys=True)
                stream.write("\n")
                stream.flush()
                os.fsync(stream.fileno())
            publish_install(stage, dotnet_root, receipt_temp, receipt_path)
        finally:
            receipt_temp.unlink(missing_ok=True)
    return 0


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except (OSError, RuntimeError, tarfile.TarError, ValueError) as error:
        raise SystemExit(f"capture runtime acquisition failed: {error}")
