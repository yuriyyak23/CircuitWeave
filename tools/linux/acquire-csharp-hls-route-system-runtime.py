#!/usr/bin/env python3
"""Acquire explicitly pinned Debian packages into a bounded relocatable system tree.

Ubuntu 26.04 acquisition requires separately pinned signed apt source evidence and
checks each manifest package against its signed Packages stanza. Other bounded
profiles retain the explicit caller-manifest trust model. The acquisition receipt
is embedded before atomic directory publication; its tree digest covers package
files only. The embedded receipt is authoritative if external receipt linking fails.
"""

import argparse
import ctypes
import errno
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import re
import shutil
import stat
import subprocess
import sys
import tempfile
import urllib.parse
import urllib.request
import tarfile

MANIFEST_SCHEMA = "circuitweave.csharp-hls-route-system-runtime-inputs/v1"
RECEIPT_SCHEMA = "circuitweave.csharp-hls-route-system-runtime-acquisition/v1"
RECEIPT_SCHEMA_V2 = "circuitweave.csharp-hls-route-system-runtime-acquisition/v2"
RECEIPT_SCHEMA_V3 = "circuitweave.csharp-hls-route-system-runtime-acquisition/v3"
RECEIPT_SCHEMA_V4 = "circuitweave.csharp-hls-route-system-runtime-acquisition/v4"
RECEIPT_SCHEMA_V5 = "circuitweave.csharp-hls-route-system-runtime-acquisition/v5"
RECEIPT_SCHEMA_V6 = "circuitweave.csharp-hls-route-system-runtime-acquisition/v6"
RECEIPT_SCHEMA_V7 = "circuitweave.csharp-hls-route-system-runtime-acquisition/v7"
RECEIPT_SCHEMA_V8 = "circuitweave.csharp-hls-route-system-runtime-acquisition/v8"
RECEIPT_SCHEMA_V9 = "circuitweave.csharp-hls-route-system-runtime-acquisition/v9"
SYSTEMD_MASK_ALIASES = frozenset({
    "etc/systemd/system-generators/systemd-gpt-auto-generator",
    "usr/lib/systemd/system/cryptdisks-early.service",
    "usr/lib/systemd/system/cryptdisks.service",
    "usr/lib/systemd/system/hwclock.service",
    "usr/lib/systemd/system/x11-common.service",
})
MAX_MANIFEST_BYTES = 1024 * 1024
MAX_ARCHIVE_BYTES = 512 * 1024 * 1024
MAX_PACKAGE_COUNT = 256
MAX_MEMBERS = 30_000
MAX_OMITTED_MAN_SYMLINKS = 4096
MAX_OMITTED_LOCALE_CATALOGS = 64
MAX_FILE_BYTES = 512 * 1024 * 1024
MAX_TOTAL_BYTES = 8 * 1024 * 1024 * 1024
SHA256 = re.compile(r"\A[0-9a-f]{64}\Z")
PACKAGE = re.compile(r"\A[a-z0-9][a-z0-9+.-]{0,127}\Z")
VERSION = re.compile(r"\A[A-Za-z0-9.+:~_-]{1,128}\Z")
ARCH = re.compile(r"\A[a-z0-9][a-z0-9-]{0,31}\Z")
FILENAME = re.compile(r"\A[a-zA-Z0-9_.+-]{1,180}\.deb\Z")
PORTABLE_RELATIVE = re.compile(r"\A[A-Za-z0-9._+-]+(?:/[A-Za-z0-9._+-]+)*\Z")
RECEIPT_FILENAME = "csharp-hls-route-system-runtime-acquisition.json"


class DanglingLinkTargetError(ValueError):
    pass


def sha256(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()


def unique_object(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError(f"duplicate JSON property: {key}")
        result[key] = value
    return result


def load_manifest(path: Path) -> tuple[dict, bytes]:
    info = path.lstat()
    if not stat.S_ISREG(info.st_mode) or not 1 <= info.st_size <= MAX_MANIFEST_BYTES:
        raise ValueError("manifest must be a bounded regular file")
    raw = path.read_bytes()
    if len(raw) != info.st_size:
        raise ValueError("manifest changed while being read")
    doc = json.loads(raw, object_pairs_hook=unique_object)
    if not isinstance(doc, dict) or set(doc) != {"schema", "distribution", "release", "architecture", "packages"}:
        raise ValueError("manifest fields do not match the exact v1 contract")
    if doc["schema"] != MANIFEST_SCHEMA:
        raise ValueError("unsupported system-runtime manifest schema")
    if (not isinstance(doc["distribution"], str) or not re.fullmatch(r"[a-z][a-z0-9-]{1,31}", doc["distribution"]) or
            not isinstance(doc["release"], str) or not re.fullmatch(r"[0-9][A-Za-z0-9.~-]{0,31}", doc["release"]) or
            not isinstance(doc["architecture"], str) or not ARCH.fullmatch(doc["architecture"])):
        raise ValueError("manifest distribution identity is malformed")
    packages = doc["packages"]
    if not isinstance(packages, list) or not 1 <= len(packages) <= MAX_PACKAGE_COUNT:
        raise ValueError("manifest package list is empty or exceeds its bound")
    seen = set()
    for item in packages:
        if not isinstance(item, dict) or set(item) != {"name", "version", "architecture", "fileName", "url", "sha256"}:
            raise ValueError("package entry fields do not match the exact v1 contract")
        if (not isinstance(item["name"], str) or not PACKAGE.fullmatch(item["name"]) or
                not isinstance(item["version"], str) or not VERSION.fullmatch(item["version"]) or
                not isinstance(item["architecture"], str) or not ARCH.fullmatch(item["architecture"]) or
                not isinstance(item["fileName"], str) or not FILENAME.fullmatch(item["fileName"]) or
                not isinstance(item["sha256"], str) or not SHA256.fullmatch(item["sha256"])):
            raise ValueError("package identity, filename or SHA-256 pin is malformed")
        parsed = urllib.parse.urlparse(item["url"])
        if parsed.scheme != "https" or not parsed.netloc or parsed.username or parsed.password or parsed.fragment:
            raise ValueError("package URL must be an HTTPS URL without credentials or fragment")
        identity = (item["name"], item["architecture"])
        if identity in seen:
            raise ValueError("manifest contains duplicate package identities")
        seen.add(identity)
    return doc, raw


def obtain(item: dict, cache: Path, offline: bool) -> Path:
    archive = cache / item["fileName"]
    if archive.is_symlink():
        raise ValueError(f"cache archive must not be a symlink: {item['fileName']}")
    if not archive.exists():
        if offline:
            raise ValueError(f"offline cache is missing {item['fileName']}")
        fd, name = tempfile.mkstemp(prefix=".cw-package-", suffix=".partial", dir=cache)
        partial = Path(name)
        try:
            request = urllib.request.Request(item["url"], headers={"User-Agent": "CircuitWeave-SystemRuntime/1"})
            total = 0
            with os.fdopen(fd, "wb") as output, urllib.request.urlopen(request, timeout=60) as response:
                while chunk := response.read(1024 * 1024):
                    total += len(chunk)
                    if total > MAX_ARCHIVE_BYTES:
                        raise ValueError("package archive exceeds compressed size bound")
                    output.write(chunk)
                output.flush()
                os.fsync(output.fileno())
            if sha256(partial) != item["sha256"]:
                raise ValueError(f"package SHA-256 mismatch: {item['fileName']}")
            os.link(partial, archive)
        finally:
            partial.unlink(missing_ok=True)
    info = archive.lstat()
    if not stat.S_ISREG(info.st_mode) or info.st_size > MAX_ARCHIVE_BYTES:
        raise ValueError(f"cached package is not a bounded regular file: {item['fileName']}")
    if sha256(archive) != item["sha256"]:
        raise ValueError(f"package SHA-256 mismatch: {item['fileName']}")
    return archive


def check_package(archive: Path, item: dict, dpkg_deb: str) -> str:
    for field, expected in (("Package", item["name"]), ("Version", item["version"]),
                            ("Architecture", item["architecture"])):
        result = subprocess.run([dpkg_deb, "--field", str(archive), field],
                                capture_output=True, text=True, timeout=30, check=False)
        if result.returncode != 0 or result.stdout.strip() != expected:
            raise ValueError(f"Debian control {field} does not match manifest for {item['fileName']}")
    return item["sha256"]


def safe_extract_package(archive: Path, destination: Path, dpkg_deb: str,
                         seen_paths: set[str], totals: list[int],
                         links: list[dict], package_row: dict) -> tuple[int, int]:
    process = subprocess.Popen([dpkg_deb, "--fsys-tarfile", str(archive)], stdout=subprocess.PIPE,
                               stderr=subprocess.PIPE)
    assert process.stdout is not None
    count = expanded = 0
    member_count = 0
    root = destination.resolve()
    try:
        with tarfile.open(fileobj=process.stdout, mode="r|*") as tar:
            for member in tar:
                member_count += 1
                if member_count > MAX_MEMBERS:
                    raise ValueError("package tar entry count exceeds acquisition bound")
                name = member.name[2:] if member.name.startswith("./") else member.name
                if name in ("", ".") and member.isdir():
                    continue
                rel = PurePosixPath(name)
                if (rel.is_absolute() or not rel.parts or (os.name == "nt" and "\\" in name) or
                        any(part in ("", ".", "..") for part in rel.parts)):
                    raise ValueError(f"unsafe package path: {member.name!r}")
                relative = rel.as_posix()
                if relative == RECEIPT_FILENAME or relative.startswith(RECEIPT_FILENAME + "/"):
                    raise ValueError("package collides with the reserved acquisition receipt path")
                if member.isdir():
                    if relative in seen_paths:
                        continue
                    target = root.joinpath(*rel.parts)
                    target.mkdir(parents=True, exist_ok=True)
                    target.resolve().relative_to(root)
                    continue
                if member.islnk():
                    if relative in seen_paths:
                        raise ValueError(f"package paths collide: {relative}")
                    if totals[0] + len(links) >= MAX_MEMBERS:
                        raise ValueError("system runtime link count exceeds acquisition bound")
                    target_path = normalize_hardlink_target(member.linkname)
                    links.append({"path": relative, "target": target_path,
                                  "kind": "hardlink", "package": package_row})
                    seen_paths.add(relative)
                    continue
                if member.issym():
                    if relative in seen_paths:
                        raise ValueError(f"package paths collide: {relative}")
                    if totals[0] + len(links) >= MAX_MEMBERS:
                        raise ValueError("system runtime link count exceeds acquisition bound")
                    target_path = normalize_link_target(relative, member.linkname)
                    links.append({"path": relative, "target": target_path,
                                  "rawTarget": member.linkname, "kind": "symlink", "package": package_row})
                    seen_paths.add(relative)
                    continue
                if not member.isfile():
                    raise ValueError(f"package contains an unsupported special entry: {member.name!r}")
                if relative in seen_paths:
                    raise ValueError(f"package paths collide: {relative}")
                if member.size < 0 or member.size > MAX_FILE_BYTES:
                    raise ValueError(f"package member exceeds file bound: {relative}")
                count += 1
                expanded += member.size
                totals[0] += 1
                totals[1] += member.size
                if totals[0] > MAX_MEMBERS or totals[1] > MAX_TOTAL_BYTES:
                    raise ValueError("expanded system runtime exceeds its file or byte bound")
                target = root.joinpath(*rel.parts)
                target.parent.mkdir(parents=True, exist_ok=True)
                target.parent.resolve().relative_to(root)
                source = tar.extractfile(member)
                if source is None:
                    raise ValueError(f"package member has no data: {relative}")
                fd = os.open(target, os.O_WRONLY | os.O_CREAT | os.O_EXCL, member.mode & 0o777)
                written = 0
                with os.fdopen(fd, "wb") as output, source:
                    while chunk := source.read(1024 * 1024):
                        written += len(chunk)
                        if written > member.size:
                            raise ValueError(f"package member expanded past header size: {relative}")
                        output.write(chunk)
                if written != member.size:
                    raise ValueError(f"package member length mismatch: {relative}")
                seen_paths.add(relative)
        stderr = process.stderr.read() if process.stderr is not None else b""
        if process.wait(timeout=30) != 0:
            raise ValueError(f"dpkg-deb failed to extract package: {stderr[:200]!r}")
    finally:
        if process.poll() is None:
            process.kill()
            process.wait()
    return count, expanded


def normalize_link_target(link_path: str, target: str) -> str:
    """Resolve a Debian symlink target lexically inside the package root."""
    if (not isinstance(target, str) or not target or (os.name == "nt" and "\\" in target) or
            "\x00" in target):
        raise ValueError("package symlink target is empty or malformed")
    absolute = target.startswith("/")
    stack = [] if absolute else link_path.split("/")[:-1]
    for part in target.split("/"):
        if part in ("", "."):
            continue
        if part == "..":
            if not stack:
                raise ValueError(f"package symlink escapes package root: {link_path} -> {target}")
            stack.pop()
            continue
        stack.append(part)
    if not stack:
        raise ValueError(f"package symlink targets package root: {link_path} -> {target}")
    return "/".join(stack)


def normalize_hardlink_target(target: str) -> str:
    """Normalize a tar hardlink target relative to the archive/package root."""
    if (not isinstance(target, str) or not target or target.startswith("/") or
            (os.name == "nt" and "\\" in target) or "\x00" in target):
        raise ValueError("package hardlink target is empty, absolute or malformed")
    parts = []
    for part in target.split("/"):
        if part in ("", "."):
            continue
        if part == "..":
            raise ValueError(f"package hardlink escapes package root: {target}")
        parts.append(part)
    if not parts:
        raise ValueError(f"package hardlink targets package root: {target}")
    return "/".join(parts)


def materialize_links(root: Path, links: list[dict], totals: list[int]) -> list[dict]:
    """Flatten internal file links into regular copies, rejecting loops and non-file targets."""
    aliases = {row["path"]: row["target"] for row in links}
    if len(aliases) != len(links):
        raise ValueError("package link paths collide")
    omissions = []
    locale_catalog_paths = set()

    def resolve(path: str, active: set[str]) -> Path:
        if path in active:
            raise ValueError(f"package link loop detected at {path}")
        if path in aliases:
            active.add(path)
            try:
                return resolve(aliases[path], active)
            finally:
                active.remove(path)
        candidate = root.joinpath(*path.split("/"))
        try:
            candidate.relative_to(root)
            info = candidate.lstat()
        except FileNotFoundError as error:
            raise DanglingLinkTargetError(f"package link target is missing: {path}") from error
        except (OSError, ValueError) as error:
            raise ValueError(f"package link target is missing or escapes package root: {path}") from error
        if not stat.S_ISREG(info.st_mode) and not stat.S_ISDIR(info.st_mode):
            raise ValueError(f"package link target is not a regular file or directory: {path}")
        return candidate

    for row in links:
        if row.get("path") == "usr/lib/environment.d/99-environment.conf":
            if (row.get("kind") != "symlink" or row.get("rawTarget") != "/etc/environment" or
                    row.get("package", {}).get("name") != "systemd"):
                raise ValueError("systemd environment alias does not match the exact policy")
            try:
                resolve(row["path"], set())
            except DanglingLinkTargetError:
                pass
            else:
                raise ValueError("systemd environment alias target is present in the acquired tree")
        if row.get("path") in SYSTEMD_MASK_ALIASES:
            if (row.get("kind") != "symlink" or row.get("rawTarget") != "/dev/null" or
                    row.get("package", {}).get("name") != "systemd"):
                raise ValueError(f"systemd masked-device alias does not match the exact policy: {row.get('path')}")
            package = row["package"]
            omissions.append({"path": row["path"], "target": "/dev/null", "reason": "masked-device-alias",
                              "package": {"name": package["name"], "version": package["version"],
                                          "architecture": package["architecture"], "fileName": package["fileName"],
                                          "archiveSha256": package["archiveSha256"]}})
            continue
        if row.get("kind") == "symlink" and row.get("rawTarget") == "/dev/null":
            raise ValueError(f"unlisted symlink to /dev/null is not permitted: {row.get('path')}")
        try:
            source = resolve(row["path"], set())
        except DanglingLinkTargetError:
            dangling_man = (row.get("kind") == "symlink" and row["path"].startswith("usr/share/man/") and
                            PORTABLE_RELATIVE.fullmatch(row["path"]) and "\\" not in row["rawTarget"])
            systemd_config_alias = (row.get("kind") == "symlink" and
                                    row["path"] == "etc/modules-load.d/modules.conf" and
                                    row["rawTarget"] == "../modules" and
                                    row["package"].get("name") == "systemd")
            systemd_environment_alias = (row.get("kind") == "symlink" and
                                         row["path"] == "usr/lib/environment.d/99-environment.conf" and
                                         row["rawTarget"] == "/etc/environment" and
                                         row["package"].get("name") == "systemd")
            locale_catalog_alias = (row.get("kind") == "symlink" and
                                    re.fullmatch(r"usr/share/locale/(?:[a-z]{2}|(?:pt_BR|zh_CN|zh_TW))/LC_TIME/coreutils\.mo",
                                                 row["path"]) is not None and
                                    row["rawTarget"] == "../LC_MESSAGES/coreutils.mo" and
                                    row["package"].get("name") == "gnu-coreutils")
            if not dangling_man and not systemd_config_alias and not systemd_environment_alias and not locale_catalog_alias:
                raise
            if locale_catalog_alias:
                locale_catalog_paths.add(row["path"])
                if len(locale_catalog_paths) > MAX_OMITTED_LOCALE_CATALOGS:
                    raise ValueError("omitted locale catalog link count exceeds its bound")
            if len(omissions) >= MAX_OMITTED_MAN_SYMLINKS:
                raise ValueError("bounded system symlink omission count exceeded")
            package = row["package"]
            omissions.append({"path": row["path"], "target": row["rawTarget"],
                              "reason": ("locale-catalog-alias" if locale_catalog_alias else
                                         "unowned-system-config-alias" if (systemd_config_alias or systemd_environment_alias) else
                                         "dangling-target"),
                              "package": {"name": package["name"], "version": package["version"],
                                          "architecture": package["architecture"],
                                          "fileName": package["fileName"],
                                          "archiveSha256": package["archiveSha256"]}})
            continue
        info = source.lstat()
        if stat.S_ISDIR(info.st_mode):
            doc_directory_alias = (row.get("kind") == "symlink" and row["path"].startswith("usr/share/doc/") and
                                   PORTABLE_RELATIVE.fullmatch(row["path"]) and "\\" not in row["rawTarget"] and
                                   source.relative_to(root).as_posix().startswith("usr/share/doc/"))
            systemd_user_directory_alias = (row.get("kind") == "symlink" and
                                            row["path"] == "etc/xdg/systemd/user" and
                                            row["rawTarget"] == "../../systemd/user" and
                                            row["package"].get("name") == "systemd" and
                                            source.relative_to(root).as_posix() == "etc/systemd/user")
            if not doc_directory_alias and not systemd_user_directory_alias:
                raise ValueError(f"package link to a directory is outside the documentation alias policy: {row['path']}")
            if len(omissions) >= MAX_OMITTED_MAN_SYMLINKS:
                raise ValueError("omitted documentation/manpage link count exceeds bound")
            package = row["package"]
            omissions.append({"path": row["path"], "target": row["rawTarget"],
                              "reason": "systemd-user-directory-alias" if systemd_user_directory_alias else "directory-alias",
                              "package": {"name": package["name"], "version": package["version"],
                                          "architecture": package["architecture"],
                                          "fileName": package["fileName"],
                                          "archiveSha256": package["archiveSha256"]}})
            continue
        if not stat.S_ISREG(info.st_mode):
            raise ValueError(f"package link target is not a regular file: {row['path']}")
        if row.get("kind") == "symlink" and row["path"] == "etc/xdg/systemd/user":
            raise ValueError("systemd user directory alias target is not a directory")
        size = info.st_size
        totals[0] += 1
        totals[1] += size
        if totals[0] > MAX_MEMBERS or totals[1] > MAX_TOTAL_BYTES or size > MAX_FILE_BYTES:
            raise ValueError("materialized system-runtime links exceed file or byte bound")
        destination = root.joinpath(*row["path"].split("/"))
        destination.parent.mkdir(parents=True, exist_ok=True)
        destination.parent.resolve().relative_to(root)
        shutil.copyfile(source, destination)
        os.chmod(destination, stat.S_IMODE(info.st_mode) & 0o777)
        if destination.stat().st_size != size:
            raise ValueError(f"materialized package symlink changed size: {row['path']}")
        row["package"]["fileCount"] += 1
        row["package"]["expandedBytes"] += size
    omissions.sort(key=lambda row: row["path"].encode("utf-8"))
    return omissions


def build_receipt(manifest: dict, manifest_bytes: bytes, dpkg_deb_version: str,
                  tree_sha: str, file_count: int, total_bytes: int,
                  package_rows: list[dict], omissions: list[dict],
                  source_evidence: dict | None = None) -> dict:
    has_doc_alias = any(item.get("reason") == "directory-alias" for item in omissions)
    has_unowned_system_config = any(item.get("reason") == "unowned-system-config-alias" for item in omissions)
    has_masked_device_alias = any(item.get("reason") == "masked-device-alias" for item in omissions)
    has_systemd_user_directory_alias = any(item.get("reason") == "systemd-user-directory-alias" for item in omissions)
    has_systemd_environment_alias = any(item.get("path") == "usr/lib/environment.d/99-environment.conf" for item in omissions)
    has_locale_catalog_alias = any(item.get("reason") == "locale-catalog-alias" for item in omissions)
    receipt_schema = (RECEIPT_SCHEMA_V9 if source_evidence is not None else
                      RECEIPT_SCHEMA_V8 if has_locale_catalog_alias else
                      RECEIPT_SCHEMA_V7 if has_systemd_environment_alias else
                      RECEIPT_SCHEMA_V6 if has_systemd_user_directory_alias else
                      RECEIPT_SCHEMA_V5 if has_masked_device_alias else
                      RECEIPT_SCHEMA_V4 if has_unowned_system_config else
                      RECEIPT_SCHEMA_V3 if has_doc_alias else RECEIPT_SCHEMA_V2 if omissions else RECEIPT_SCHEMA)
    serialized_omissions = omissions if receipt_schema in (RECEIPT_SCHEMA_V3, RECEIPT_SCHEMA_V4,
                                                            RECEIPT_SCHEMA_V5, RECEIPT_SCHEMA_V6,
                                                            RECEIPT_SCHEMA_V7, RECEIPT_SCHEMA_V8,
                                                            RECEIPT_SCHEMA_V9) else [
        {key: value for key, value in item.items() if key != "reason"} for item in omissions]
    receipt = {"schema": receipt_schema,
               "manifestSha256": hashlib.sha256(manifest_bytes).hexdigest(),
               "distribution": manifest["distribution"], "release": manifest["release"],
               "architecture": manifest["architecture"], "dpkgDebVersion": dpkg_deb_version,
               "treeSha256": tree_sha, "fileCount": file_count, "totalBytes": total_bytes,
               "packages": package_rows}
    if omissions:
        if len(omissions) > MAX_OMITTED_MAN_SYMLINKS:
            raise ValueError("omitted documentation/manpage link count exceeds bound")
        if receipt_schema in (RECEIPT_SCHEMA_V3, RECEIPT_SCHEMA_V4, RECEIPT_SCHEMA_V5,
                              RECEIPT_SCHEMA_V6, RECEIPT_SCHEMA_V7, RECEIPT_SCHEMA_V8,
                              RECEIPT_SCHEMA_V9):
            receipt["omittedSymlinkCount"] = len(omissions)
            receipt["omittedSymlinks"] = serialized_omissions
        else:
            receipt["omittedDanglingManSymlinkCount"] = len(omissions)
            receipt["omittedDanglingManSymlinks"] = serialized_omissions
    if source_evidence is not None:
        receipt["sourceEvidenceSha256"] = source_evidence["sourceEvidenceSha256"]
        receipt["sourceSnapshotSha256"] = source_evidence["sourceSnapshotSha256"]
        receipt["repositorySignerFingerprint"] = source_evidence["repositorySignerFingerprint"]
        receipt["omittedSymlinkCount"] = len(omissions)
        receipt["omittedSymlinks"] = serialized_omissions
    return receipt


def verify_source_evidence(snapshot: Path, manifest: Path, expected_manifest_sha256: str,
                           expected_package_count: int) -> dict:
    """Authenticate package pins against the separately pinned Ubuntu archive key."""
    original_info = snapshot.lstat()
    resolved = snapshot.resolve(strict=True)
    info = resolved.lstat()
    if (not stat.S_ISREG(original_info.st_mode) or not stat.S_ISREG(info.st_mode) or
            info.st_size < 1 or info.st_size > 256 * 1024 * 1024):
        raise ValueError("source evidence must be a bounded regular file")
    before = sha256(resolved)
    verifier = Path(__file__).with_name("verify-csharp-hls-route-system-runtime-source.py")
    result = subprocess.run([sys.executable, str(verifier), "--snapshot", str(resolved),
                             "--manifest", str(manifest.resolve(strict=True))],
                            capture_output=True, text=True, timeout=300, check=False)
    if result.returncode != 0:
        raise ValueError("signed source evidence verification failed: " + result.stderr.strip()[:512])
    if sha256(resolved) != before:
        raise ValueError("source evidence changed while it was being verified")
    try:
        verified = json.loads(result.stdout, object_pairs_hook=unique_object)
    except (json.JSONDecodeError, ValueError) as error:
        raise ValueError("source evidence verifier returned malformed output") from error
    expected_fields = {"status", "sourceSnapshotSha256", "packageManifestSha256",
                       "packageCount", "repositoryCount", "indexCount"}
    if (not isinstance(verified, dict) or set(verified) != expected_fields or verified["status"] != "Verified" or
            not SHA256.fullmatch(str(verified["sourceSnapshotSha256"])) or
            not SHA256.fullmatch(str(verified["packageManifestSha256"])) or
            verified["packageManifestSha256"] != expected_manifest_sha256 or
            verified["packageCount"] != expected_package_count or
            verified["repositoryCount"] != 2 or verified["indexCount"] != 3):
        raise ValueError("source evidence verifier result does not match its exact contract")
    return {"sourceEvidenceSha256": before,
            "sourceSnapshotSha256": verified["sourceSnapshotSha256"],
            "repositorySignerFingerprint": "F6ECB3762474EDA9D21B7022871920D1991BC93C"}


def tree_identity(root: Path) -> tuple[str, list[dict], int]:
    rows = []
    total = 0
    for current, dirs, names in os.walk(root, followlinks=False):
        current_path = Path(current)
        for name in dirs:
            if (current_path / name).is_symlink():
                raise ValueError("acquired package tree contains a directory link")
        for name in names:
            path = current_path / name
            info = path.lstat()
            if not stat.S_ISREG(info.st_mode):
                raise ValueError("acquired package tree contains a non-regular entry")
            size = info.st_size
            total += size
            if size > MAX_FILE_BYTES or total > MAX_TOTAL_BYTES:
                raise ValueError("acquired package tree exceeds size bounds")
            rows.append({"path": path.relative_to(root).as_posix(), "bytes": size,
                         "sha256": sha256(path), "executable": bool(info.st_mode & 0o111)})
            if len(rows) > MAX_MEMBERS:
                raise ValueError("acquired package tree exceeds file count bound")
    rows.sort(key=lambda row: row["path"].encode("utf-8"))
    canonical = json.dumps(rows, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
    return hashlib.sha256(canonical).hexdigest(), rows, total


def publish(stage: Path, runtime: Path, receipt_temp: Path, receipt: Path,
            receipt_bytes: bytes) -> None:
    """Atomically publish the tree with its authoritative receipt; external link is convenience."""
    embedded_receipt = stage / RECEIPT_FILENAME
    if embedded_receipt.exists() or embedded_receipt.is_symlink():
        raise ValueError("staged package tree collides with the reserved acquisition receipt path")
    with embedded_receipt.open("xb") as stream:
        stream.write(receipt_bytes)
        stream.flush()
        os.fsync(stream.fileno())
    installed = False
    try:
        atomic_rename_noreplace(stage, runtime)
        installed = True
        os.link(receipt_temp, receipt)
    except Exception:
        if installed:
            shutil.rmtree(runtime)
        raise
    finally:
        receipt_temp.unlink(missing_ok=True)


def atomic_rename_noreplace(source: Path, destination: Path) -> None:
    """Rename a directory atomically without replacing an existing destination."""
    if sys.platform.startswith("linux"):
        libc = ctypes.CDLL(None, use_errno=True)
        renameat2 = getattr(libc, "renameat2", None)
        if renameat2 is None:
            raise OSError(errno.ENOSYS, "renameat2 is unavailable; refusing racy publication", str(destination))
        renameat2.argtypes = (ctypes.c_int, ctypes.c_char_p, ctypes.c_int, ctypes.c_char_p, ctypes.c_uint)
        renameat2.restype = ctypes.c_int
        result = renameat2(-100, os.fsencode(source), -100, os.fsencode(destination), 1)  # RENAME_NOREPLACE
        if result != 0:
            code = ctypes.get_errno()
            raise OSError(code, os.strerror(code), str(destination))
        return
    # Windows os.rename fails when destination exists, including an empty directory.
    os.rename(source, destination)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--manifest", required=True, type=Path)
    parser.add_argument("--cache-dir", required=True, type=Path)
    parser.add_argument("--runtime-dir", required=True, type=Path)
    parser.add_argument("--receipt", required=True, type=Path)
    parser.add_argument("--source-evidence", type=Path,
                        help="signed Ubuntu 26.04 apt snapshot tar.gz verified against the manifest")
    parser.add_argument("--dpkg-deb", default="dpkg-deb")
    parser.add_argument("--offline", action="store_true")
    args = parser.parse_args()
    if any(not p.is_absolute() for p in (args.manifest, args.cache_dir, args.runtime_dir, args.receipt)):
        parser.error("manifest, cache and output paths must be absolute")
    manifest, raw_manifest = load_manifest(args.manifest)
    source_evidence = None
    if (manifest["distribution"], manifest["release"]) == ("ubuntu", "26.04"):
        if args.source_evidence is None:
            raise ValueError("Ubuntu 26.04 acquisition requires --source-evidence")
        source_evidence = verify_source_evidence(args.source_evidence, args.manifest,
                                                 hashlib.sha256(raw_manifest).hexdigest(),
                                                 len(manifest["packages"]))
    elif args.source_evidence is not None:
        raise ValueError("--source-evidence is currently supported only for the pinned Ubuntu 26.04 profile")
    cache = args.cache_dir.resolve()
    cache.mkdir(parents=True, exist_ok=True)
    runtime = args.runtime_dir.parent.resolve() / args.runtime_dir.name
    receipt = args.receipt.parent.resolve() / args.receipt.name
    runtime.parent.mkdir(parents=True, exist_ok=True)
    receipt.parent.mkdir(parents=True, exist_ok=True)
    if runtime.exists() or runtime.is_symlink() or receipt.exists() or receipt.is_symlink():
        raise ValueError("runtime and receipt outputs must be new")
    if runtime.parent.stat().st_dev != receipt.parent.stat().st_dev:
        raise ValueError("runtime and receipt must share a filesystem for rollback-safe publication")
    version = subprocess.run([args.dpkg_deb, "--version"], capture_output=True, text=True, timeout=30, check=False)
    if version.returncode != 0 or not version.stdout.strip():
        raise ValueError("dpkg-deb version could not be established")
    archives = [obtain(item, cache, args.offline) for item in manifest["packages"]]
    with tempfile.TemporaryDirectory(prefix="cw-route-system-", dir=runtime.parent) as temporary:
        temp_root = Path(temporary)
        stage = temp_root / "runtime"
        stage.mkdir()
        seen: set[str] = set()
        totals = [0, 0]
        links: list[dict] = []
        package_rows = []
        for archive, item in zip(archives, manifest["packages"]):
            check_package(archive, item, args.dpkg_deb)
            package_row = {"name": item["name"], "version": item["version"],
                           "architecture": item["architecture"], "fileName": item["fileName"],
                           "archiveSha256": item["sha256"], "fileCount": 0,
                           "expandedBytes": 0}
            count, expanded = safe_extract_package(archive, stage, args.dpkg_deb,
                                                   seen, totals, links, package_row)
            package_row["fileCount"] += count
            package_row["expandedBytes"] += expanded
            package_rows.append(package_row)
        omissions = materialize_links(stage, links, totals)
        tree_sha, rows, total = tree_identity(stage)
        receipt_doc = build_receipt(manifest, raw_manifest, version.stdout.splitlines()[0],
                                    tree_sha, len(rows), total, package_rows, omissions, source_evidence)
        receipt_bytes = (json.dumps(receipt_doc, ensure_ascii=False, separators=(",", ":")) + "\n").encode("utf-8")
        fd, name = tempfile.mkstemp(prefix=f".{receipt.name}.", suffix=".partial", dir=receipt.parent)
        receipt_temp = Path(name)
        try:
            with os.fdopen(fd, "wb") as stream:
                stream.write(receipt_bytes)
                stream.flush()
                os.fsync(stream.fileno())
            publish(stage, runtime, receipt_temp, receipt, receipt_bytes)
        finally:
            receipt_temp.unlink(missing_ok=True)
    result = {"status": "Acquired", "runtimeDir": str(runtime),
              "receipt": str(receipt), "treeSha256": tree_sha,
              "fileCount": len(rows), "totalBytes": total}
    if source_evidence is not None:
        result["sourceEvidenceSha256"] = source_evidence["sourceEvidenceSha256"]
        result["sourceSnapshotSha256"] = source_evidence["sourceSnapshotSha256"]
        result["repositorySignerFingerprint"] = source_evidence["repositorySignerFingerprint"]
    print(json.dumps(result, separators=(",", ":")))
    return 0


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except (OSError, ValueError, json.JSONDecodeError, tarfile.TarError, subprocess.SubprocessError) as error:
        print(f"system runtime acquisition refused: {error}", file=sys.stderr)
        raise SystemExit(2)
