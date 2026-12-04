#!/usr/bin/env python3
"""Verify Ubuntu signed apt metadata for a pinned system-runtime package manifest.

This verifies provenance evidence; it does not acquire/extract packages or mutate
the acquisition receipt. Ubuntu archive signer identity is deliberately pinned
in code so the evidence descriptor cannot choose its own trust root.
"""

import argparse
import hashlib
import io
import json
import os
from pathlib import Path
import re
import shutil
import stat
import subprocess
import sys
import tarfile

SNAPSHOT_SCHEMA = "circuitweave.csharp-hls-route-system-runtime-source-snapshot/v1"
MANIFEST_SCHEMA = "circuitweave.csharp-hls-route-system-runtime-inputs/v1"
UBUNTU_ARCHIVE_FINGERPRINT = "F6ECB3762474EDA9D21B7022871920D1991BC93C"
UBUNTU_ARCHIVE_KEYRING_SHA256 = "80a36b0a6de2f69f49d2df75ef473ccde121e9e190b9ea01d20a4f63778d5c31"
MAX_TAR_BYTES = 256 * 1024 * 1024
MAX_EXPANDED_BYTES = 256 * 1024 * 1024
MAX_MEMBERS = 16
MAX_DESCRIPTOR_BYTES = 2 * 1024 * 1024
MAX_MANIFEST_BYTES = 1024 * 1024
MAX_ROUTE_LOCK_BYTES = 16 * 1024 * 1024
MAX_ROUTE_COMPONENT_BYTES = 32 * 1024 * 1024
MAX_INDEX_BYTES = 128 * 1024 * 1024
MAX_PARAGRAPH_BYTES = 2 * 1024 * 1024
SHA256 = re.compile(r"\A[0-9a-f]{64}\Z")
PACKAGE = re.compile(r"\A[a-z0-9][a-z0-9+.-]{0,127}\Z")
VERSION = re.compile(r"\A[A-Za-z0-9.+:~_-]{1,128}\Z")
ARCH = re.compile(r"\A[a-z0-9][a-z0-9-]{0,31}\Z")
SAFE_PATH = re.compile(r"\A[A-Za-z0-9._+@/-]{1,256}\Z")


def unique_object(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError("duplicate JSON property: " + key)
        result[key] = value
    return result


def parse_json(raw: bytes, label: str):
    try:
        return json.loads(raw, object_pairs_hook=unique_object)
    except (UnicodeDecodeError, json.JSONDecodeError) as error:
        raise ValueError(label + " is not valid UTF-8 JSON") from error


def canonical_json(value) -> bytes:
    return json.dumps(value, ensure_ascii=False, sort_keys=True, separators=(",", ":")).encode("utf-8")


def digest(raw: bytes) -> str:
    return hashlib.sha256(raw).hexdigest()


def require_exact_object(value, fields: set[str], label: str) -> dict:
    if not isinstance(value, dict) or set(value) != fields:
        raise ValueError(label + " fields do not match the exact contract")
    return value


def safe_member_name(name: str, *, allow_directory_trailing_slash: bool = False) -> str:
    if not isinstance(name, str) or not SAFE_PATH.fullmatch(name) or "\\" in name or name.startswith("/"):
        raise ValueError("unsafe source-evidence archive path")
    raw_parts = name.split("/")
    if allow_directory_trailing_slash and raw_parts[-1] == "":
        raw_parts.pop()
    if not raw_parts or any(part in ("", ".", "..") for part in raw_parts):
        raise ValueError("unsafe source-evidence archive path")
    # Check the raw separators/components before PurePosixPath can erase `.` or
    # repeated `/` components and make two distinct archive names aliases.
    if name != "/".join(raw_parts) and not (
            allow_directory_trailing_slash and name == "/".join(raw_parts) + "/"):
        raise ValueError("source-evidence archive path is not canonical")
    return name


def read_source_archive(path: Path) -> dict[str, bytes]:
    info = path.lstat()
    if not path.is_file() or path.is_symlink() or info.st_size < 1 or info.st_size > MAX_TAR_BYTES:
        raise ValueError("source evidence must be a bounded regular tar.gz file")
    files = {}
    directories = set()
    names = set()
    total = 0
    try:
        with tarfile.open(path, mode="r:gz") as archive:
            for member in archive:
                if len(names) >= MAX_MEMBERS:
                    raise ValueError("source evidence member count exceeds bound")
                name = safe_member_name(member.name, allow_directory_trailing_slash=member.isdir())
                # Treat a directory's optional trailing slash as archive syntax,
                # not a distinct logical path. This also rejects file/directory
                # collisions such as `metadata` and `metadata/`.
                member_identity = name[:-1] if member.isdir() and name.endswith("/") else name
                if member_identity in names:
                    raise ValueError("source evidence archive contains duplicate members")
                names.add(member_identity)
                if member.isdir():
                    directories.add(member_identity)
                    continue
                if not member.isfile() or member.issparse() or member.size < 0:
                    raise ValueError("source evidence must contain unique regular files only")
                if member.size > MAX_INDEX_BYTES:
                    raise ValueError("source evidence member exceeds byte bound")
                total += member.size
                if total > MAX_EXPANDED_BYTES:
                    raise ValueError("source evidence expanded size exceeds bound")
                stream = archive.extractfile(member)
                if stream is None:
                    raise ValueError("source evidence member has no payload")
                with stream:
                    payload = stream.read(member.size + 1)
                if len(payload) != member.size:
                    raise ValueError("source evidence member size differs from tar header")
                files[name] = payload
    except (tarfile.TarError, OSError) as error:
        raise ValueError("source evidence archive is malformed") from error
    if "source-snapshot.json" not in files or len(files) < 3:
        raise ValueError("source evidence descriptor or files are missing")
    if any(not any(file_path.startswith(directory + "/") for file_path in files) for directory in directories):
        raise ValueError("source evidence contains an unbound directory")
    return files


def load_manifest(path: Path) -> tuple[dict, bytes]:
    info = path.lstat()
    if not path.is_file() or path.is_symlink() or info.st_size < 1 or info.st_size > MAX_MANIFEST_BYTES:
        raise ValueError("package manifest must be a bounded regular file")
    raw = path.read_bytes()
    if len(raw) != info.st_size:
        raise ValueError("package manifest changed while being read")
    document = parse_json(raw, "package manifest")
    require_exact_object(document, {"schema", "distribution", "release", "architecture", "packages"}, "manifest")
    if (document["schema"] != MANIFEST_SCHEMA or document["distribution"] != "ubuntu" or
            document["release"] != "26.04" or document["architecture"] != "amd64"):
        raise ValueError("manifest is not the pinned Ubuntu 26.04 amd64 contract")
    packages = document["packages"]
    if not isinstance(packages, list) or not 1 <= len(packages) <= 256:
        raise ValueError("manifest package list is empty or oversized")
    seen = set()
    for item in packages:
        require_exact_object(item, {"name", "version", "architecture", "fileName", "url", "sha256"}, "manifest package")
        if (not isinstance(item["name"], str) or not PACKAGE.fullmatch(item["name"]) or
                not isinstance(item["version"], str) or not VERSION.fullmatch(item["version"]) or
                not isinstance(item["architecture"], str) or not ARCH.fullmatch(item["architecture"]) or
                not isinstance(item["fileName"], str) or not re.fullmatch(r"[A-Za-z0-9_.+-]{1,180}\.deb", item["fileName"]) or
                not isinstance(item["sha256"], str) or not SHA256.fullmatch(item["sha256"])):
            raise ValueError("manifest package identity or archive SHA is malformed")
        identity = item["name"], item["architecture"]
        if identity in seen:
            raise ValueError("manifest repeats a package identity")
        seen.add(identity)
    return document, raw


def load_descriptor(files: dict[str, bytes], manifest_raw: bytes) -> dict:
    descriptor = parse_json(files["source-snapshot.json"], "source snapshot descriptor")
    require_exact_object(descriptor, {"architecture", "distribution", "files", "packageBindings",
                                      "packageManifestSha256", "release", "repositories", "schema",
                                      "sourceSnapshotSha256", "trustedKeyring"}, "source descriptor")
    if (descriptor["schema"] != SNAPSHOT_SCHEMA or descriptor["distribution"] != "ubuntu" or
            descriptor["release"] != "26.04" or descriptor["architecture"] != "amd64"):
        raise ValueError("source snapshot identity is unsupported")
    if descriptor["packageManifestSha256"] != digest(manifest_raw):
        raise ValueError("source snapshot does not bind the supplied package manifest bytes")

    file_rows = descriptor["files"]
    if not isinstance(file_rows, list) or not 1 <= len(file_rows) <= MAX_MEMBERS - 1:
        raise ValueError("source snapshot file inventory is empty or oversized")
    expected_files = {"source-snapshot.json"}
    canonical_rows = []
    last_path = ""
    for row in file_rows:
        require_exact_object(row, {"bytes", "path", "sha256"}, "source file row")
        name = safe_member_name(row["path"])
        if name == "source-snapshot.json" or name in expected_files or name not in files:
            raise ValueError("source snapshot inventory has duplicate or absent file")
        if name.encode("utf-8") <= last_path.encode("utf-8"):
            raise ValueError("source snapshot file inventory is not bytewise ordered")
        last_path = name
        payload = files[name]
        if (not isinstance(row["bytes"], int) or isinstance(row["bytes"], bool) or row["bytes"] != len(payload) or
                not isinstance(row["sha256"], str) or not SHA256.fullmatch(row["sha256"]) or
                row["sha256"] != digest(payload)):
            raise ValueError("source snapshot file length or SHA-256 mismatch: " + name)
        expected_files.add(name)
        canonical_rows.append(row)
    if set(files) != expected_files:
        raise ValueError("source evidence contains files outside its exact inventory")
    snapshot_id = digest(canonical_json(canonical_rows))
    if descriptor["sourceSnapshotSha256"] != snapshot_id:
        raise ValueError("source snapshot identity digest mismatch")

    trusted = descriptor["trustedKeyring"]
    require_exact_object(trusted, {"file", "fingerprints", "sha256"}, "trusted keyring")
    keyring_path = safe_member_name(trusted["file"])
    if (keyring_path not in files or trusted["sha256"] != digest(files[keyring_path]) or
            trusted["sha256"] != UBUNTU_ARCHIVE_KEYRING_SHA256):
        raise ValueError("trusted Ubuntu keyring is missing or has the wrong digest")
    if trusted["fingerprints"] != [UBUNTU_ARCHIVE_FINGERPRINT]:
        raise ValueError("trusted keyring fingerprint is not the pinned Ubuntu archive key")
    return descriptor


def verify_signature(inrelease: bytes, keyring: Path, gpgv: str) -> None:
    if len(inrelease) > 4 * 1024 * 1024:
        raise ValueError("InRelease metadata exceeds byte bound")
    with tempfile_named_file(inrelease, ".InRelease") as release_path:
        result = subprocess.run([gpgv, "--status-fd", "1", "--keyring", str(keyring), str(release_path)],
                                capture_output=True, timeout=60, check=False)
    if result.returncode != 0:
        raise ValueError("gpgv rejected Ubuntu InRelease signature")
    status = result.stdout.decode("utf-8", "strict")
    valid = re.findall(r"^\[GNUPG:\] VALIDSIG ([0-9A-Fa-f]{40,64})(?: |$)", status, re.MULTILINE)
    if len(valid) != 1 or valid[0].upper() != UBUNTU_ARCHIVE_FINGERPRINT:
        raise ValueError("InRelease signer fingerprint differs from the pinned Ubuntu archive key")


class tempfile_named_file:
    """Small context manager that owns exactly one ephemeral verification input."""
    def __init__(self, payload: bytes, suffix: str):
        import tempfile
        self._temporary = tempfile.NamedTemporaryFile(prefix="cw-apt-source-", suffix=suffix, delete=False)
        self.path = Path(self._temporary.name)
        self._temporary.write(payload)
        self._temporary.flush()
        os.fsync(self._temporary.fileno())
        self._temporary.close()

    def __enter__(self):
        return self.path

    def __exit__(self, _kind, _value, _traceback):
        self.path.unlink(missing_ok=True)


def parse_release_index_hashes(inrelease: bytes) -> dict[str, tuple[str, int]]:
    text = inrelease.decode("utf-8", "strict")
    if not text.startswith("-----BEGIN PGP SIGNED MESSAGE-----\n") or "\n-----BEGIN PGP SIGNATURE-----\n" not in text:
        raise ValueError("metadata is not an inline-signed InRelease file")
    match = re.search(r"(?m)^SHA256:\n((?:[ \t][^\n]*\n)+)", text)
    if match is None:
        raise ValueError("signed InRelease has no SHA256 index table")
    result = {}
    for line in match.group(1).splitlines():
        parts = line.split()
        if len(parts) != 3 or not SHA256.fullmatch(parts[0]) or not parts[1].isdigit():
            raise ValueError("malformed signed InRelease SHA256 row")
        size, name = int(parts[1]), parts[2]
        if size < 0 or size > 8 * 1024 * 1024 * 1024 or not SAFE_PATH.fullmatch(name) or name in result:
            raise ValueError("duplicate or out-of-bound signed index row")
        result[name] = parts[0], size
    return result


def parse_packages_index(raw: bytes) -> dict[tuple[str, str, str], tuple[str, str]]:
    if len(raw) > MAX_INDEX_BYTES:
        raise ValueError("Packages index exceeds byte bound")
    try:
        text = raw.decode("utf-8", "strict")
    except UnicodeDecodeError as error:
        raise ValueError("Packages index is not UTF-8") from error
    rows = {}
    paragraph = {}
    paragraph_bytes = 0

    def finish():
        if not paragraph:
            return
        fields = ("Package", "Version", "Architecture", "Filename", "SHA256")
        if any(field not in paragraph for field in fields):
            raise ValueError("Packages stanza lacks a required archive binding field")
        package, version, architecture = (paragraph[field] for field in fields[:3])
        key = package, version, architecture
        if key in rows or not SHA256.fullmatch(paragraph["SHA256"]):
            raise ValueError("duplicate or malformed Packages stanza identity/hash")
        rows[key] = paragraph["Filename"], paragraph["SHA256"]
        paragraph.clear()

    for line in io.StringIO(text):
        paragraph_bytes += len(line.encode("utf-8"))
        if paragraph_bytes > MAX_PARAGRAPH_BYTES:
            raise ValueError("Packages stanza exceeds byte bound")
        if line in ("\n", "\r\n"):
            finish()
            paragraph_bytes = 0
            continue
        if line[:1].isspace():
            if not paragraph:
                raise ValueError("Packages continuation line has no preceding field")
            continue
        name, separator, value = line.rstrip("\r\n").partition(":")
        if not separator or not re.fullmatch(r"[A-Za-z0-9-]{1,64}", name) or name in paragraph:
            raise ValueError("malformed or duplicate Packages field")
        paragraph[name] = value.strip()
    finish()
    return rows


def verify_snapshot(snapshot_path: Path, manifest_path: Path, gpgv: str = "gpgv") -> dict:
    manifest, manifest_raw = load_manifest(manifest_path)
    archive_files = read_source_archive(snapshot_path)
    descriptor = load_descriptor(archive_files, manifest_raw)
    with tempfile_named_file(archive_files[descriptor["trustedKeyring"]["file"]], ".gpg") as keyring:
        repositories = descriptor["repositories"]
        if not isinstance(repositories, list) or len(repositories) != 2:
            raise ValueError("source snapshot must contain exactly release and security repositories")
        indices = {}
        repo_by_id = {}
        for repository in repositories:
            require_exact_object(repository, {"baseUri", "inReleaseFile", "inReleaseSha256", "indexes",
                                               "signerFingerprint", "sourceId", "suite"}, "repository")
            source_id = repository["sourceId"]
            if source_id in repo_by_id or source_id not in ("release", "security"):
                raise ValueError("duplicate or unsupported apt source identity")
            expected_suite = "resolute" if source_id == "release" else "resolute-security"
            if repository["suite"] != expected_suite or repository["signerFingerprint"] != UBUNTU_ARCHIVE_FINGERPRINT:
                raise ValueError("repository suite or signer identity differs from the pinned contract")
            expected_uri = "https://archive.ubuntu.com/ubuntu" if source_id == "release" else "https://security.ubuntu.com/ubuntu"
            if repository["baseUri"] != expected_uri:
                raise ValueError("apt repository URI differs from the pinned Ubuntu source")
            release_name = safe_member_name(repository["inReleaseFile"])
            release_bytes = archive_files.get(release_name)
            if release_bytes is None or digest(release_bytes) != repository["inReleaseSha256"]:
                raise ValueError("InRelease bytes do not match the repository pin")
            verify_signature(release_bytes, keyring, gpgv)
            release_hashes = parse_release_index_hashes(release_bytes)
            index_rows = repository["indexes"]
            if not isinstance(index_rows, list) or not 1 <= len(index_rows) <= 8:
                raise ValueError("repository index list is empty or oversized")
            for index in index_rows:
                require_exact_object(index, {"bytes", "file", "path", "sha256"}, "repository index")
                index_file = safe_member_name(index["file"])
                index_path = index["path"]
                if not isinstance(index_path, str) or not SAFE_PATH.fullmatch(index_path):
                    raise ValueError("repository index path is malformed")
                payload = archive_files.get(index_file)
                signed = release_hashes.get(index_path)
                if (payload is None or signed is None or not isinstance(index["bytes"], int) or
                        isinstance(index["bytes"], bool) or index["bytes"] != len(payload) or
                        index["sha256"] != digest(payload) or signed != (index["sha256"], len(payload))):
                    raise ValueError("Packages index does not match its signed InRelease SHA256 row")
                key = source_id, index_path
                if key in indices:
                    raise ValueError("duplicate package index identity")
                indices[key] = parse_packages_index(payload)
            repo_by_id[source_id] = repository
        if set(repo_by_id) != {"release", "security"}:
            raise ValueError("release and security apt sources are both required")

    bindings = descriptor["packageBindings"]
    if not isinstance(bindings, list) or len(bindings) != len(manifest["packages"]):
        raise ValueError("source package binding count differs from manifest")
    expected_by_identity = {(item["name"], item["version"], item["architecture"]): item
                            for item in manifest["packages"]}
    seen = set()
    for binding in bindings:
        require_exact_object(binding, {"architecture", "archiveSha256", "filename", "indexPath", "name",
                                       "sourceId", "version"}, "package binding")
        identity = binding["name"], binding["version"], binding["architecture"]
        item = expected_by_identity.get(identity)
        if item is None or identity in seen or binding["archiveSha256"] != item["sha256"]:
            raise ValueError("source package binding identity or archive SHA differs from manifest")
        repo = repo_by_id.get(binding["sourceId"])
        if repo is None:
            raise ValueError("source package binding names an absent repository")
        index_key = binding["sourceId"], binding["indexPath"]
        stanza = indices.get(index_key, {}).get(identity)
        if stanza is None or stanza[0] != binding["filename"] or stanza[1] != item["sha256"]:
            raise ValueError("manifest package is not bound by its signed Packages stanza")
        from urllib.parse import urlparse
        parsed_url = urlparse(item["url"])
        allowed_hosts = {"archive.ubuntu.com", "security.ubuntu.com"}
        if (parsed_url.scheme != "https" or parsed_url.netloc not in allowed_hosts or
                parsed_url.query or parsed_url.fragment or parsed_url.username or parsed_url.password or
                not parsed_url.path.startswith("/ubuntu/")):
            raise ValueError("manifest package URL is outside its signed apt repository: " + item["name"])
        # Ubuntu's archive and security mirrors may carry the same signed
        # package archive. The URL path and the signed SHA-256 stanza bind the
        # bytes; the downloader endpoint itself is not used as trust evidence.
        url_path = parsed_url.path.removeprefix("/ubuntu/")
        if url_path != binding["filename"]:
            raise ValueError("manifest package URL does not select the signed Packages filename")
        seen.add(identity)
    if seen != set(expected_by_identity):
        raise ValueError("signed repository evidence does not cover every manifest package")
    return {"status": "Verified", "sourceSnapshotSha256": descriptor["sourceSnapshotSha256"],
            "packageManifestSha256": descriptor["packageManifestSha256"],
            "packageCount": len(bindings), "repositoryCount": len(repo_by_id), "indexCount": len(indices)}


def read_route_file(root: Path, relative: str, max_bytes: int) -> bytes:
    name = safe_member_name(relative)
    current = root
    for part in name.split("/"):
        current = current / part
        try:
            mode = current.lstat().st_mode
        except OSError as error:
            raise ValueError("route-bound system artifact is missing: " + relative) from error
        if stat.S_ISLNK(mode):
            raise ValueError("route-bound system artifact traverses a symbolic link: " + relative)
    if not stat.S_ISREG(mode) or current.stat().st_size < 1 or current.stat().st_size > max_bytes:
        raise ValueError("route-bound system artifact is not a bounded regular file: " + relative)
    raw = current.read_bytes()
    if len(raw) != current.stat().st_size:
        raise ValueError("route-bound system artifact changed while being read: " + relative)
    return raw


def verify_route_binding(route_root: Path, expected_route_lock_sha256: str,
                         snapshot_path: Path, manifest_path: Path, verification: dict) -> dict:
    """Bind verified Ubuntu evidence to files in a runtime tree and its parent route lock."""
    expected_route_lock_sha256 = expected_route_lock_sha256.lower()
    if not SHA256.fullmatch(expected_route_lock_sha256):
        raise ValueError("route lock SHA-256 pin is malformed")
    if not route_root.is_absolute():
        raise ValueError("route root must be absolute")
    try:
        root_mode = route_root.lstat().st_mode
    except OSError as error:
        raise ValueError("route root is missing") from error
    if not stat.S_ISDIR(root_mode) or stat.S_ISLNK(root_mode):
        raise ValueError("route root must be a non-symlink directory")

    route_container = route_root.parent
    try:
        container_mode = route_container.lstat().st_mode
    except OSError as error:
        raise ValueError("route container is missing") from error
    if not stat.S_ISDIR(container_mode) or stat.S_ISLNK(container_mode):
        raise ValueError("route container must be a non-symlink directory")
    route_lock_relative = "csharp-hls-generator-route-runtime-lock.json"
    route_lock_raw = read_route_file(route_container, route_lock_relative, MAX_ROUTE_LOCK_BYTES)
    route_lock_sha = digest(route_lock_raw)
    if route_lock_sha != expected_route_lock_sha256:
        raise ValueError("route lock bytes differ from the external SHA-256 pin")
    route_lock = parse_json(route_lock_raw, "route lock")
    require_exact_object(route_lock, {"schema", "runtime", "rid", "sourceHead", "sourceSnapshotSha256",
                                      "producerImageSha256", "components", "fileCount", "totalBytes",
                                      "files", "pathEncoding"}, "route lock")
    if (route_lock["schema"] != "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v9" or
            route_lock["runtime"] != "csharp-hls-generator-route-runtime" or route_lock["rid"] != "linux-x64"):
        raise ValueError("route lock is not the supported linux-x64 v9 contract")
    components = route_lock["components"]
    if not isinstance(components, dict) or "system" not in components:
        raise ValueError("route lock has no system-runtime component")
    system = require_exact_object(components["system"], {
        "lockSha256", "lockPath", "manifestSha256", "manifestPath", "receiptSha256", "receiptPath",
        "treeSha256", "distribution", "release", "architecture", "sourceEvidenceSha256",
        "sourceEvidencePath", "sourceSnapshotSha256", "repositorySignerFingerprint",
        "packageFileInventoryPath", "packageFileInventorySha256"}, "route system component")

    rows = route_lock["files"]
    if (not isinstance(rows, list) or not isinstance(route_lock["fileCount"], int) or
            isinstance(route_lock["fileCount"], bool) or len(rows) != route_lock["fileCount"] or
            not isinstance(route_lock["totalBytes"], int) or isinstance(route_lock["totalBytes"], bool)):
        raise ValueError("route lock file inventory totals are malformed")
    row_by_path = {}
    total_bytes = 0
    for row in rows:
        require_exact_object(row, {"path", "bytes", "sha256", "executable"}, "route lock file row")
        path, size, file_sha = row["path"], row["bytes"], row["sha256"]
        if (not isinstance(path, str) or not path or path in row_by_path or
                not isinstance(size, int) or isinstance(size, bool) or size < 0 or
                not isinstance(file_sha, str) or not SHA256.fullmatch(file_sha) or
                not isinstance(row["executable"], bool)):
            raise ValueError("route lock file row is duplicated or malformed")
        row_by_path[path] = row
        total_bytes += size
    if total_bytes != route_lock["totalBytes"]:
        raise ValueError("route lock total bytes differ from its file inventory")

    bindings = {
        "manifestPath": ("manifestSha256", manifest_path, MAX_MANIFEST_BYTES),
        "sourceEvidencePath": ("sourceEvidenceSha256", snapshot_path, MAX_TAR_BYTES),
        "receiptPath": ("receiptSha256", None, MAX_ROUTE_COMPONENT_BYTES),
        "lockPath": ("lockSha256", None, MAX_ROUTE_COMPONENT_BYTES),
        "packageFileInventoryPath": ("packageFileInventorySha256", None, MAX_ROUTE_COMPONENT_BYTES),
    }
    component_bytes = {}
    root_resolved = route_root.resolve(strict=True)
    for path_field, (sha_field, supplied_path, byte_bound) in bindings.items():
        relative = system[path_field]
        safe_member_name(relative)
        expected_file = (root_resolved / Path(*relative.split("/"))).resolve(strict=True)
        if expected_file != root_resolved / Path(*relative.split("/")):
            raise ValueError("route-bound system path resolves through a link: " + relative)
        if supplied_path is not None and supplied_path.resolve(strict=True) != expected_file:
            raise ValueError("verified source input is not the file named by the route lock: " + relative)
        raw = read_route_file(root_resolved, relative, byte_bound)
        file_sha = digest(raw)
        row = row_by_path.get(relative)
        if row is None or row["bytes"] != len(raw) or row["sha256"] != file_sha or system[sha_field] != file_sha:
            raise ValueError("route lock, system component and file bytes do not agree: " + relative)
        component_bytes[path_field] = raw

    receipt = parse_json(component_bytes["receiptPath"], "system acquisition receipt")
    if (not isinstance(receipt, dict) or receipt.get("schema") != "circuitweave.csharp-hls-route-system-runtime-acquisition/v9" or
            receipt.get("manifestSha256") != system["manifestSha256"] or
            receipt.get("sourceEvidenceSha256") != system["sourceEvidenceSha256"] or
            receipt.get("sourceSnapshotSha256") != system["sourceSnapshotSha256"] or
            receipt.get("treeSha256") != system["treeSha256"] or
            receipt.get("repositorySignerFingerprint") != system["repositorySignerFingerprint"] or
            receipt.get("distribution") != system["distribution"] or receipt.get("release") != system["release"] or
            receipt.get("architecture") != system["architecture"]):
        raise ValueError("system acquisition receipt does not agree with route component pins")
    if (system["distribution"] != "ubuntu" or system["release"] != "26.04" or
            system["architecture"] != "amd64" or
            system["manifestSha256"] != verification["packageManifestSha256"] or
            system["sourceEvidenceSha256"] != digest(component_bytes["sourceEvidencePath"]) or
            system["sourceSnapshotSha256"] != verification["sourceSnapshotSha256"]):
        raise ValueError("verified Ubuntu source evidence does not agree with route component pins")
    if (snapshot_path.resolve(strict=True) != root_resolved / Path(*system["sourceEvidencePath"].split("/")) or
            manifest_path.resolve(strict=True) != root_resolved / Path(*system["manifestPath"].split("/"))):
        raise ValueError("source verifier inputs are not the route-locked files")
    return {"status": "Verified", "routeLockSha256": route_lock_sha,
            "sourceHead": route_lock["sourceHead"], "sourceSnapshotSha256": route_lock["sourceSnapshotSha256"],
            "producerImageSha256": route_lock["producerImageSha256"],
            "systemRuntimeTreeSha256": system["treeSha256"], "systemRuntimeSourceSnapshotSha256": system["sourceSnapshotSha256"],
            "boundArtifactCount": len(bindings)}


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--snapshot", required=True, type=Path)
    parser.add_argument("--manifest", required=True, type=Path)
    parser.add_argument("--route-root", type=Path,
                        help="optional installed runtime directory; its parent must contain the route lock")
    parser.add_argument("--route-lock-sha256",
                        help="external SHA-256 pin required with --route-root")
    parser.add_argument("--gpgv", default="gpgv")
    args = parser.parse_args()
    if (args.route_root is None) != (args.route_lock_sha256 is None):
        parser.error("--route-root and --route-lock-sha256 must be supplied together")
    if not shutil.which(args.gpgv):
        parser.error("gpgv executable was not found")
    result = verify_snapshot(args.snapshot, args.manifest, args.gpgv)
    if args.route_root is not None:
        result["routeBinding"] = verify_route_binding(args.route_root, args.route_lock_sha256,
                                                       args.snapshot, args.manifest, result)
    print(json.dumps(result, separators=(",", ":")))
    return 0


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except (OSError, ValueError, subprocess.SubprocessError, tarfile.TarError) as error:
        print("source evidence verification refused: " + str(error), file=sys.stderr)
        raise SystemExit(2)
