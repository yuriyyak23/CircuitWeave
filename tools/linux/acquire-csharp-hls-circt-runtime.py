#!/usr/bin/env python3
"""Acquire, verify, and atomically stage the pinned CIRCT firtool runtime."""

import argparse
import ctypes
import io
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import shutil
import struct
import subprocess
import sys
import tarfile
import tempfile
import urllib.request

MANIFEST_V1 = Path(__file__).resolve().parent / "pins" / "csharp-hls-circt-runtime-inputs.v1.json"
MANIFEST = Path(__file__).resolve().parent / "pins" / "csharp-hls-circt-runtime-inputs.v2.json"
MAX_ARCHIVE_BYTES = 160_000_000
MAX_UNPACKED_BYTES = 1_500_000_000
MAX_MEMBERS = 20_000
MAX_RECEIPT_BYTES = 64_000


def sha256(path):
    h = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()


def tree_identity(root):
    rows = []
    total = 0
    for current, dirs, names in os.walk(root, followlinks=False):
        base = Path(current)
        for name in dirs:
            p = base / name
            if p.is_symlink():
                raise ValueError("directory symlinks are not permitted")
        for name in names:
            p = base / name
            rel = p.relative_to(root).as_posix()
            if not rel.isascii() or any(x in ("", ".", "..") for x in rel.split("/")):
                raise ValueError("tree path is outside portable path grammar")
            if p.is_symlink():
                target = os.readlink(p).replace(os.sep, "/")
                resolved = p.resolve(strict=True)
                resolved.relative_to(root.resolve())
                if not resolved.is_file():
                    raise ValueError("symlink target is not a regular file")
                rows.append({"path": rel, "symlink": target})
            else:
                st = p.stat()
                if not p.is_file():
                    raise ValueError("special filesystem entry")
                total += st.st_size
                if len(rows) >= MAX_MEMBERS or total > MAX_UNPACKED_BYTES:
                    raise ValueError("tree exceeds acquisition bounds")
                rows.append({"path": rel, "bytes": st.st_size, "sha256": sha256(p),
                             "executable": bool(st.st_mode & 0o111)})
    rows.sort(key=lambda r: r["path"].encode("utf-8"))
    encoded = json.dumps(rows, sort_keys=True, separators=(",", ":")).encode()
    return hashlib.sha256(encoded).hexdigest(), len(rows), total


def safe_extract(archive, destination, prefix):
    root = destination.resolve()
    files = dirs = links = 0
    total = 0
    with tarfile.open(archive, "r:gz") as tar:
        members = tar.getmembers()
        if len(members) > MAX_MEMBERS:
            raise ValueError("archive exceeds member-count bound")
        selected = []
        for m in members:
            raw = m.name
            if not raw or "\\" in raw or "\0" in raw or raw.startswith("/"):
                raise ValueError("unsafe archive member path")
            parts = raw.split("/")
            if parts[-1] == "":
                parts.pop()
            if not parts or any(x in ("", ".", "..") for x in parts):
                raise ValueError("unsafe archive member path")
            if parts[0] != prefix:
                raise ValueError("archive member outside pinned top-level directory")
            selected.append((m, parts))
        # Create directories before payloads; do not follow archive-created symlinks as parents.
        for m, parts in selected:
            target = root.joinpath(*parts)
            parent = target.parent
            if m.isdir():
                if target.exists() and not target.is_dir():
                    raise ValueError("archive path collision")
                target.mkdir(parents=True, exist_ok=True)
                target.resolve().relative_to(root)
                dirs += 1
            elif m.isfile():
                if m.size < 0 or m.size > MAX_UNPACKED_BYTES:
                    raise ValueError("archive member exceeds size bound")
                total += m.size
                files += 1
                if files + dirs + links > MAX_MEMBERS or total > MAX_UNPACKED_BYTES:
                    raise ValueError("archive expanded closure exceeds bounds")
                parent.mkdir(parents=True, exist_ok=True)
                parent.resolve().relative_to(root)
                if target.exists() or target.is_symlink():
                    raise ValueError("duplicate archive path")
                src = tar.extractfile(m)
                if src is None:
                    raise ValueError("regular archive member has no payload")
                fd = os.open(target, os.O_CREAT | os.O_EXCL | os.O_WRONLY, m.mode & 0o777)
                with os.fdopen(fd, "wb") as out, src:
                    shutil.copyfileobj(src, out, 1024 * 1024)
                os.chmod(target, m.mode & 0o777)
                if target.stat().st_size != m.size:
                    raise ValueError("archive member length mismatch")
            elif m.issym():
                links += 1
                if files + dirs + links > MAX_MEMBERS:
                    raise ValueError("archive expanded closure exceeds bounds")
                # Defer link creation so no later member can write through it.
            else:
                raise ValueError("hard links and special archive entries are forbidden")
        for m, parts in selected:
            if not m.issym():
                continue
            link = m.linkname
            if not link or "\\" in link or "\0" in link or link.startswith("/"):
                raise ValueError("unsafe symlink target")
            stack = parts[:-1]
            for item in link.split("/"):
                if item in ("", "."):
                    raise ValueError("unsafe symlink target")
                if item == "..":
                    if not stack:
                        raise ValueError("symlink escapes archive root")
                    stack.pop()
                else:
                    stack.append(item)
            if not stack or stack[0] != prefix:
                raise ValueError("symlink escapes pinned top-level directory")
            target = root.joinpath(*parts)
            resolved = root.joinpath(*stack)
            resolved.resolve(strict=True).relative_to(root)
            if not resolved.is_file():
                raise ValueError("symlink must point to a regular file")
            target.parent.resolve().relative_to(root)
            if target.exists() or target.is_symlink():
                raise ValueError("duplicate archive path")
            target.symlink_to(os.path.relpath(resolved, target.parent))
    return files, total


def verify_elf(path):
    with path.open("rb") as f:
        header = f.read(64)
    if len(header) != 64 or header[:4] != b"\x7fELF" or header[4:6] != b"\x02\x01":
        raise ValueError("firtool is not a 64-bit little-endian ELF executable")
    if struct.unpack_from("<H", header, 18)[0] != 62:
        raise ValueError("firtool ELF machine is not x86_64")
    if os.name != "nt" and not (path.stat().st_mode & 0o111):
        raise ValueError("firtool executable bit is missing")


def verify_runtime(root, pins):
    exe = root / pins["runtime"]["executablePath"]
    if sha256(exe) != pins["runtime"]["executableSha256"]:
        raise ValueError("firtool executable SHA-256 mismatch")
    verify_elf(exe)
    try:
        result = subprocess.run([str(exe), "--version"], check=True, text=True,
                                stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=30)
    except (OSError, subprocess.SubprocessError) as e:
        raise ValueError("firtool runtime version smoke failed") from e
    lines = result.stdout.splitlines()
    if pins["runtime"]["versionLine"] not in lines:
        raise ValueError("firtool version output does not match pinned release")
    return pins["runtime"]["versionLine"]


def deb_data_member(path):
    """Return the bounded data.tar.* payload from a Debian ar container."""
    data = path.read_bytes()
    if len(data) > MAX_ARCHIVE_BYTES or not data.startswith(b"!<arch>\n"):
        raise ValueError("runtime dependency is not a bounded Debian ar archive")
    pos = 8
    found = None
    while pos < len(data):
        if pos + 60 > len(data):
            raise ValueError("truncated Debian ar header")
        header = data[pos:pos + 60]
        if header[58:60] != b"`\n":
            raise ValueError("invalid Debian ar header")
        name = header[:16].decode("ascii", "strict").strip().rstrip("/")
        try:
            size = int(header[48:58].decode("ascii").strip())
        except ValueError as exc:
            raise ValueError("invalid Debian ar member length") from exc
        start = pos + 60
        end = start + size
        if size < 0 or end > len(data):
            raise ValueError("Debian ar member exceeds input bounds")
        if name.startswith("data.tar"):
            if found is not None:
                raise ValueError("Debian package has multiple data members")
            found = data[start:end]
        pos = end + (size & 1)
    if found is None:
        raise ValueError("Debian package has no data archive")
    return found


def extract_z3(deb, destination, pinned_path, copyright_path=None,
               copyright_destination=None, copyright_sha256=None, copyright_bytes=None):
    """Extract the pinned shared library and optional hash-pinned package copyright file."""
    wanted = {pinned_path}
    if copyright_path is not None:
        if (not isinstance(copyright_path, str) or not copyright_path or
                copyright_destination is None or not isinstance(copyright_sha256, str) or
                len(copyright_sha256) != 64 or not isinstance(copyright_bytes, int) or copyright_bytes < 0):
            raise ValueError("pinned package copyright metadata is malformed")
        wanted.add(copyright_path)
    outputs = {}
    payload = deb_data_member(deb)
    # Current Ubuntu .deb files use zstd data archives. dpkg-deb is part of the target
    # Ubuntu provisioning and safely exposes the package's data tar without installing it.
    if payload.startswith(b"\x28\xb5\x2f\xfd"):
        try:
            result = subprocess.run(["dpkg-deb", "--fsys-tarfile", str(deb)], check=True,
                                    stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=60)
        except (OSError, subprocess.SubprocessError) as exc:
            raise ValueError("could not decode pinned zstd Debian data archive") from exc
        if len(result.stdout) > 128_000_000:
            raise ValueError("decoded Debian data archive exceeds bound")
        payload = result.stdout
    output = None
    total = 0
    tar_mode = "r:*" if payload.startswith((b"\x1f\x8b", b"BZh", b"\xfd7zXZ")) else "r:"
    with tarfile.open(fileobj=io.BytesIO(payload), mode=tar_mode) as tar:
        members = tar.getmembers()
        if len(members) > MAX_MEMBERS:
            raise ValueError("runtime dependency exceeds member-count bound")
        for member in members:
            name = member.name
            while name.startswith("./"):
                name = name[2:]
            if name in ("", ".") and member.isdir():
                continue
            if not name or "\\" in name or "\0" in name or name.startswith("/"):
                raise ValueError("unsafe runtime dependency member path")
            parts = name.split("/")
            if parts[-1] == "" and member.isdir():
                parts.pop()
            if any(part in ("", ".", "..") for part in parts):
                raise ValueError("unsafe runtime dependency member path")
            if member.issym():
                linkname = member.linkname
                if not linkname or "\\" in linkname or "\0" in linkname or linkname.startswith("/"):
                    raise ValueError("unsafe runtime dependency symlink")
                stack = parts[:-1]
                for item in linkname.split("/"):
                    if item in ("", "."):
                        raise ValueError("unsafe runtime dependency symlink")
                    if item == "..":
                        if not stack:
                            raise ValueError("runtime dependency symlink escapes package")
                        stack.pop()
                    else:
                        stack.append(item)
                continue
            if member.isdir():
                continue
            if not member.isfile():
                raise ValueError("runtime dependency contains hard link or special file")
            if member.size < 0 or member.size > MAX_UNPACKED_BYTES:
                raise ValueError("runtime dependency member exceeds size bound")
            total += member.size
            if total > MAX_UNPACKED_BYTES:
                raise ValueError("runtime dependency expanded size exceeds bound")
            if name in wanted:
                if name in outputs:
                    raise ValueError("duplicate pinned runtime dependency path")
                source = tar.extractfile(member)
                if source is None:
                    raise ValueError("pinned runtime dependency has no payload")
                output = source.read(member.size + 1)
                if len(output) != member.size:
                    raise ValueError("pinned runtime dependency length mismatch")
                outputs[name] = output
    if pinned_path not in outputs:
        raise ValueError("Debian package omitted pinned libz3 runtime")
    if copyright_path is not None:
        license_bytes = outputs.get(copyright_path)
        if license_bytes is None:
            raise ValueError("Debian package omitted pinned copyright/license evidence")
        if len(license_bytes) != copyright_bytes or hashlib.sha256(license_bytes).hexdigest() != copyright_sha256:
            raise ValueError("Debian package copyright/license evidence size or SHA-256 mismatch")
    if destination.is_symlink():
        raise ValueError("runtime library destination must not be a symlink")
    destination.mkdir(parents=True, exist_ok=True)
    if not destination.is_dir():
        raise ValueError("runtime library destination is not a directory")
    target = destination / "libz3.so.4"
    fd = os.open(target, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o644)
    with os.fdopen(fd, "wb") as stream:
        stream.write(outputs[pinned_path])
        stream.flush()
        os.fsync(stream.fileno())
    if copyright_path is not None:
        copyright_destination = Path(copyright_destination)
        if copyright_destination.is_symlink():
            raise ValueError("runtime copyright destination must not be a symlink")
        copyright_destination.parent.mkdir(parents=True, exist_ok=True)
        fd = os.open(copyright_destination, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o644)
        with os.fdopen(fd, "wb") as stream:
            stream.write(outputs[copyright_path])
            stream.flush()
            os.fsync(stream.fileno())
    return target


def obtain(asset, cache, offline):
    path = cache / asset["fileName"]
    if path.exists():
        if not path.is_file() or path.stat().st_size != asset["bytes"] or sha256(path) != asset["sha256"]:
            raise ValueError("cached asset size or SHA-256 mismatch")
        return path
    if offline:
        raise ValueError("offline cache is missing pinned asset")
    fd, name = tempfile.mkstemp(prefix=".circt-", suffix=".partial", dir=cache)
    partial = Path(name)
    try:
        request = urllib.request.Request(asset["url"], headers={"User-Agent": "CircuitWeave-CIRCT/1"})
        length = 0
        with os.fdopen(fd, "wb") as out, urllib.request.urlopen(request, timeout=60) as response:
            while True:
                chunk = response.read(1024 * 1024)
                if not chunk:
                    break
                length += len(chunk)
                if length > asset["bytes"] or length > MAX_ARCHIVE_BYTES:
                    raise ValueError("download exceeds pinned size")
                out.write(chunk)
            out.flush()
            os.fsync(out.fileno())
        if length != asset["bytes"] or sha256(partial) != asset["sha256"]:
            raise ValueError("download size or SHA-256 mismatch")
        # Atomic no-replace cache publication via hard link.
        os.link(partial, path)
        return path
    finally:
        partial.unlink(missing_ok=True)


def rename_noreplace(source, destination):
    if sys.platform.startswith("linux"):
        libc = ctypes.CDLL(None, use_errno=True)
        fn = getattr(libc, "renameat2", None)
        if fn is None:
            raise ValueError("atomic no-replace install requires renameat2")
        fn.argtypes = [ctypes.c_int, ctypes.c_char_p, ctypes.c_int, ctypes.c_char_p, ctypes.c_uint]
        fn.restype = ctypes.c_int
        if fn(-100, os.fsencode(source), -100, os.fsencode(destination), 1) != 0:
            e = ctypes.get_errno()
            raise OSError(e, os.strerror(e), str(destination))
    elif os.name == "nt":
        os.rename(source, destination)
    else:
        raise ValueError("atomic no-replace install is unsupported on this platform")


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--cache-dir", required=True, type=Path)
    parser.add_argument("--install-dir", required=True, type=Path)
    parser.add_argument("--pins", type=Path, default=MANIFEST)
    parser.add_argument("--offline", action="store_true")
    args = parser.parse_args(argv)
    try:
        if not args.cache_dir.is_absolute() or not args.install_dir.is_absolute():
            raise ValueError("cache and install paths must be absolute")
        pins_path = args.pins.resolve()
        pins = json.loads(pins_path.read_text(encoding="utf-8"))
        schema = pins.get("schema")
        if schema not in ("circuitweave.csharp-hls-circt-runtime-inputs/v1",
                          "circuitweave.csharp-hls-circt-runtime-inputs/v2"):
            raise ValueError("unsupported CIRCT pin schema")
        if schema.endswith("/v2"):
            dependency = pins.get("runtimeDependency")
            if not isinstance(dependency, dict):
                raise ValueError("v2 CIRCT pin manifest is missing runtimeDependency")
            relative = PurePosixPath(dependency.get("runtimeCopyrightPath", ""))
            if (not dependency.get("copyrightFilePath") or not dependency.get("licenseEvidence") or
                    relative.is_absolute() or not relative.parts or
                    any(part in ("", ".", "..") for part in relative.parts) or
                    not isinstance(dependency.get("copyrightBytes"), int) or
                    not isinstance(dependency.get("copyrightSha256"), str) or
                    len(dependency["copyrightSha256"]) != 64 or
                    any(ch not in "0123456789abcdef" for ch in dependency["copyrightSha256"])):
                raise ValueError("v2 CIRCT pin manifest must contain bounded package copyright evidence")
        cache = args.cache_dir.resolve()
        cache.mkdir(parents=True, exist_ok=True)
        dest = args.install_dir.parent.resolve() / args.install_dir.name
        if dest.exists() or dest.is_symlink():
            raise ValueError("install directory already exists")
        dest.parent.mkdir(parents=True, exist_ok=True)
        asset = pins["asset"]
        archive = obtain(asset, cache, args.offline)
        dep_pin = pins["runtimeDependency"]
        dep_asset = {"fileName": dep_pin["filename"], "url": dep_pin["url"],
                     "bytes": dep_pin["bytes"], "sha256": dep_pin["sha256"]}
        dep_archive = obtain(dep_asset, cache, args.offline)
        with tempfile.TemporaryDirectory(prefix=".cw-circt-stage-", dir=dest.parent) as temp:
            stage_parent = Path(temp)
            stage = stage_parent / "runtime"
            stage.mkdir()
            safe_extract(archive, stage, pins["runtime"]["topLevelDirectory"])
            runtime = stage / pins["runtime"]["topLevelDirectory"]
            if not runtime.is_dir():
                raise ValueError("archive omitted pinned top-level directory")
            libs = runtime / dep_pin["runtimeLibraryDirectory"]
            if libs.is_symlink() or not libs.is_dir():
                raise ValueError("pinned firtool RUNPATH library directory is missing or unsafe")
            license_dest = runtime.joinpath(*PurePosixPath(dep_pin["runtimeCopyrightPath"]).parts) if schema.endswith("/v2") else None
            if license_dest is not None:
                try:
                    license_dest.resolve(strict=False).relative_to(runtime.resolve())
                except ValueError as exc:
                    raise ValueError("pinned runtime copyright path escapes the CIRCT runtime") from exc
            libz3 = extract_z3(dep_archive, libs, dep_pin["runtimeFile"],
                dep_pin.get("copyrightFilePath"), license_dest,
                dep_pin.get("copyrightSha256"), dep_pin.get("copyrightBytes"))
            if not libz3.is_file():
                raise ValueError("libz3 runtime was not staged")
            version = verify_runtime(runtime, pins)
            tree_sha, count, total = tree_identity(stage)
            receipt = {"schema": "circuitweave.csharp-hls-circt-runtime-acquisition/v2" if schema.endswith("/v2") else "circuitweave.csharp-hls-circt-runtime-acquisition/v1",
                       "manifestSha256": hashlib.sha256(pins_path.read_bytes()).hexdigest(),
                       "asset": {"fileName": asset["fileName"], "bytes": asset["bytes"], "sha256": asset["sha256"]},
                       "releaseTag": pins["source"]["releaseTag"], "sourceCommit": pins["source"]["sourceCommit"],
                       "runtimeDependency": {"package": dep_pin["package"], "version": dep_pin["version"],
                                              "filename": dep_pin["filename"], "bytes": dep_pin["bytes"],
                                              "sha256": dep_pin["sha256"],
                                              "file": pins["runtime"]["topLevelDirectory"] + "/" + dep_pin["runtimeLibraryDirectory"] + "/libz3.so.4",
                                              "resolution": "firtool ELF RUNPATH; no LD_LIBRARY_PATH required",
                                              **({"copyrightFile": dep_pin["runtimeCopyrightPath"],
                                                  "copyrightBytes": dep_pin["copyrightBytes"],
                                                  "copyrightSha256": dep_pin["copyrightSha256"],
                                                  "licenseEvidence": dep_pin["licenseEvidence"]}
                                                 if schema.endswith("/v2") else {})},
                       "runtimeVersion": version, "executableSha256": pins["runtime"]["executableSha256"],
                       "treeSha256": tree_sha, "fileCount": count, "totalBytes": total}
            data = (json.dumps(receipt, sort_keys=True, indent=2) + "\n").encode()
            if len(data) > MAX_RECEIPT_BYTES:
                raise ValueError("receipt exceeds bound")
            (stage / "acquisition-receipt.json").write_bytes(data)
            rename_noreplace(stage, dest)
        print(json.dumps({"status": "Installed", "installDirectory": str(dest), **receipt}, separators=(",", ":")))
        return 0
    except (OSError, ValueError, KeyError, TypeError, json.JSONDecodeError, tarfile.TarError) as e:
        print(json.dumps({"status": "Refused", "reason": str(e)[:512]}, separators=(",", ":")), file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
