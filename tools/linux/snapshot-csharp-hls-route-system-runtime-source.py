#!/usr/bin/env python3
"""Build signed, reproducible Ubuntu 26.04 apt-source evidence for route inputs.

Online mode reads only the pinned Ubuntu archive origins. Offline mode consumes
the exact metadata filenames documented by --help. This writes evidence only;
it never changes apt sources or package state.
"""

import argparse
import gzip
import hashlib
import importlib.util
import io
import json
import lzma
import os
from pathlib import Path
import re
import stat
import sys
import tarfile
from urllib.error import HTTPError, URLError
from urllib.parse import urlparse
from urllib.request import HTTPRedirectHandler, Request, build_opener

_VERIFIER_PATH = Path(__file__).with_name("verify-csharp-hls-route-system-runtime-source.py")
_SPEC = importlib.util.spec_from_file_location("cw_route_system_source_verifier", _VERIFIER_PATH)
_VERIFIER = importlib.util.module_from_spec(_SPEC)
_SPEC.loader.exec_module(_VERIFIER)

REPOSITORIES = {
    "release": {
        "baseUri": "https://archive.ubuntu.com/ubuntu",
        "suite": "resolute",
        "inReleaseUrl": "https://archive.ubuntu.com/ubuntu/dists/resolute/InRelease",
        "inReleaseFile": "metadata/release.InRelease",
    },
    "security": {
        "baseUri": "https://security.ubuntu.com/ubuntu",
        "suite": "resolute-security",
        "inReleaseUrl": "https://security.ubuntu.com/ubuntu/dists/resolute-security/InRelease",
        "inReleaseFile": "metadata/security.InRelease",
    },
}
COMPONENTS = ("main", "universe")
MAX_DOWNLOAD_BYTES = _VERIFIER.MAX_INDEX_BYTES
MAX_OUTPUT_BYTES = _VERIFIER.MAX_TAR_BYTES


def _sha256(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def _safe_input(path: Path, limit: int, label: str) -> bytes:
    info = path.lstat()
    if not stat.S_ISREG(info.st_mode) or info.st_size < 1 or info.st_size > limit:
        raise ValueError(f"{label} must be a bounded, regular, non-symlink file: {path.name}")
    data = path.read_bytes()
    if len(data) != info.st_size:
        raise ValueError(f"{label} changed while being read: {path.name}")
    return data


def _package_source(package: dict) -> tuple[str, str]:
    parsed = urlparse(package["url"])
    if (parsed.scheme != "https" or parsed.username or parsed.password or parsed.query or parsed.fragment or
            parsed.netloc not in {"archive.ubuntu.com", "security.ubuntu.com"} or
            not parsed.path.startswith("/ubuntu/pool/")):
        raise ValueError("package URL is outside the two pinned Ubuntu HTTPS origins: " + package["name"])
    parts = parsed.path.split("/")
    if len(parts) < 7 or parts[1:3] != ["ubuntu", "pool"] or parts[3] not in COMPONENTS:
        raise ValueError("package URL does not select a canonical Ubuntu main/universe pool path: " + package["name"])
    if (any(part in ("", ".", "..") for part in parts[1:]) or
            "/".join(parts[2:]) != package["url"].split("/ubuntu/", 1)[-1]):
        raise ValueError("package URL path does not match its pinned filename: " + package["name"])
    # The URL host is only a transport origin. Ubuntu archive and security
    # mirrors may publish the same package with different signed stanzas, so
    # bind against the signed release/security indexes below.
    return parts[3], "/".join(parts[2:])


class _SameOriginRedirects(HTTPRedirectHandler):
    def redirect_request(self, request, fp, code, message, headers, new_url):
        old, new = urlparse(request.full_url), urlparse(new_url)
        if (old.scheme != "https" or new.scheme != "https" or old.netloc != new.netloc or
                new.username or new.password or new.query or new.fragment):
            raise ValueError("Ubuntu metadata redirect left its pinned HTTPS origin")
        return super().redirect_request(request, fp, code, message, headers, new_url)


def _download(url: str, limit: int = MAX_DOWNLOAD_BYTES) -> bytes:
    parsed = urlparse(url)
    expected_suite = "resolute" if parsed.netloc == "archive.ubuntu.com" else "resolute-security"
    allowed_path = re.fullmatch(
        rf"/ubuntu/dists/{re.escape(expected_suite)}/(?:InRelease|(?:main|universe)/binary-amd64/Packages\.xz)",
        parsed.path)
    if (parsed.scheme != "https" or parsed.netloc not in {"archive.ubuntu.com", "security.ubuntu.com"} or
            parsed.username or parsed.password or parsed.query or parsed.fragment or not allowed_path):
        raise ValueError("metadata URL is outside the pinned Ubuntu HTTPS origins")
    request = Request(url, headers={"User-Agent": "CircuitWeave-HLS-Source-Snapshot/1"})
    try:
        with build_opener(_SameOriginRedirects()).open(request, timeout=45) as response:
            if response.geturl() != url:
                raise ValueError("Ubuntu metadata response URL differs from its pinned request")
            declared = response.headers.get("Content-Length")
            if declared is not None and (not declared.isdigit() or int(declared) > limit):
                raise ValueError("Ubuntu metadata response exceeds its byte bound")
            data = response.read(limit + 1)
    except (HTTPError, URLError, TimeoutError, OSError) as error:
        raise ValueError("failed to retrieve pinned Ubuntu metadata") from error
    if not data or len(data) > limit:
        raise ValueError("Ubuntu metadata response is empty or exceeds its byte bound")
    return data


def _read_offline_metadata(directory: Path, keyring: bytes) -> dict[str, bytes]:
    root_info = directory.lstat()
    if not stat.S_ISDIR(root_info.st_mode) or directory.is_symlink():
        raise ValueError("offline metadata path must be an existing real directory")
    files: dict[str, bytes] = {}
    for source_id, repository in REPOSITORIES.items():
        name = "release.InRelease" if source_id == "release" else "security.InRelease"
        files[repository["inReleaseFile"]] = _safe_input(directory / name, 4 * 1024 * 1024, "InRelease")
        for component in COMPONENTS:
            filename = f"{source_id}.{component}.Packages"
            archive_name = f"metadata/{filename}"
            files[archive_name] = _safe_input(directory / filename, MAX_DOWNLOAD_BYTES, "Packages index")
    files["metadata/ubuntu-archive-keyring.gpg"] = keyring
    return files


def _decompress_signed_xz(compressed: bytes, label: str) -> bytes:
    try:
        decoder = lzma.LZMADecompressor(memlimit=MAX_DOWNLOAD_BYTES)
        payload = decoder.decompress(compressed, max_length=MAX_DOWNLOAD_BYTES + 1)
    except (lzma.LZMAError, EOFError) as error:
        raise ValueError("Ubuntu Packages.xz index is malformed: " + label) from error
    if len(payload) > MAX_DOWNLOAD_BYTES or not decoder.eof or decoder.unused_data:
        raise ValueError("Ubuntu Packages.xz index exceeds bounds or is not one complete stream: " + label)
    return payload


def _read_online_metadata(keyring: bytes) -> dict[str, bytes]:
    files: dict[str, bytes] = {}
    for source_id, repository in REPOSITORIES.items():
        inrelease = _download(repository["inReleaseUrl"], 4 * 1024 * 1024)
        files[repository["inReleaseFile"]] = inrelease
        signed_rows = _VERIFIER.parse_release_index_hashes(inrelease)
        for component in COMPONENTS:
            index_path = f"{component}/binary-amd64/Packages"
            compressed_path = index_path + ".xz"
            raw_pin = signed_rows.get(index_path)
            compressed_pin = signed_rows.get(compressed_path)
            if raw_pin is None or compressed_pin is None:
                raise ValueError("signed InRelease lacks a required raw/Packages.xz index pair: " + index_path)
            url = f"{repository['baseUri']}/dists/{repository['suite']}/{compressed_path}"
            archive_name = f"metadata/{source_id}.{component}.Packages"
            compressed = _download(url, MAX_DOWNLOAD_BYTES)
            if (len(compressed), _sha256(compressed)) != (compressed_pin[1], compressed_pin[0]):
                raise ValueError("downloaded Packages.xz differs from its signed InRelease row: " + compressed_path)
            raw = _decompress_signed_xz(compressed, compressed_path)
            if (len(raw), _sha256(raw)) != (raw_pin[1], raw_pin[0]):
                raise ValueError("decompressed Packages index differs from its signed InRelease row: " + index_path)
            files[archive_name] = raw
    files["metadata/ubuntu-archive-keyring.gpg"] = keyring
    return files


def _build_descriptor(manifest: dict, manifest_raw: bytes, metadata: dict[str, bytes]) -> dict:
    indexes_by_source = {}
    index_file_rows = {}
    for source_id, repository in REPOSITORIES.items():
        inrelease = metadata[repository["inReleaseFile"]]
        hashes = _VERIFIER.parse_release_index_hashes(inrelease)
        source_indexes = {}
        for component in COMPONENTS:
            archive_name = f"metadata/{source_id}.{component}.Packages"
            if archive_name not in metadata:
                continue
            index_path = f"{component}/binary-amd64/Packages"
            signed = hashes.get(index_path)
            payload = metadata[archive_name]
            if signed is None or signed != (_sha256(payload), len(payload)):
                raise ValueError("Packages index bytes do not match the signed InRelease SHA256 row: " + index_path)
            source_indexes[component] = _VERIFIER.parse_packages_index(payload)
            index_file_rows[(source_id, component)] = {
                "bytes": len(payload), "file": archive_name, "path": index_path,
                "sha256": _sha256(payload),
            }
        indexes_by_source[source_id] = source_indexes

    bindings = []
    for package in manifest["packages"]:
        component, url_path = _package_source(package)
        identity = (package["name"], package["version"], package["architecture"])
        matches = [source_id for source_id in REPOSITORIES
                   if indexes_by_source.get(source_id, {}).get(component, {}).get(identity) ==
                   (url_path, package["sha256"])]
        if not matches:
            raise ValueError("signed Packages stanza does not match package manifest: " + package["name"])
        # Prefer the release index for deterministic binding when both signed
        # repositories carry the exact same package identity and archive hash.
        source_id = matches[0]
        bindings.append({
            "architecture": package["architecture"], "archiveSha256": package["sha256"],
            "filename": url_path, "indexPath": f"{component}/binary-amd64/Packages",
            "name": package["name"], "sourceId": source_id, "version": package["version"],
        })

    file_rows = [
        {"bytes": len(payload), "path": path, "sha256": _sha256(payload)}
        for path, payload in sorted(metadata.items(), key=lambda row: row[0].encode("utf-8"))
    ]
    canonical_rows = _VERIFIER.canonical_json(file_rows)
    return {
        "architecture": manifest["architecture"], "distribution": manifest["distribution"],
        "files": file_rows, "packageBindings": bindings,
        "packageManifestSha256": _sha256(manifest_raw), "release": manifest["release"],
        "repositories": [
            {
                "baseUri": repository["baseUri"], "inReleaseFile": repository["inReleaseFile"],
                "inReleaseSha256": _sha256(metadata[repository["inReleaseFile"]]),
                "indexes": [index_file_rows[(source_id, component)]
                            for component in COMPONENTS if (source_id, component) in index_file_rows],
                "signerFingerprint": _VERIFIER.UBUNTU_ARCHIVE_FINGERPRINT,
                "sourceId": source_id, "suite": repository["suite"],
            }
            for source_id, repository in REPOSITORIES.items()
        ],
        "schema": _VERIFIER.SNAPSHOT_SCHEMA, "sourceSnapshotSha256": _sha256(canonical_rows),
        "trustedKeyring": {
            "file": "metadata/ubuntu-archive-keyring.gpg",
            "fingerprints": [_VERIFIER.UBUNTU_ARCHIVE_FINGERPRINT],
            "sha256": _sha256(metadata["metadata/ubuntu-archive-keyring.gpg"]),
        },
    }


def _verify_metadata_signatures(metadata: dict[str, bytes], keyring: bytes, gpgv: str) -> None:
    if _sha256(keyring) != _VERIFIER.UBUNTU_ARCHIVE_KEYRING_SHA256:
        raise ValueError("Ubuntu archive keyring does not match the pinned trust-root SHA-256")
    import tempfile
    with tempfile.NamedTemporaryFile(prefix="cw-ubuntu-keyring-", suffix=".gpg", delete=True) as stream:
        stream.write(keyring)
        stream.flush()
        keyring_path = Path(stream.name)
        for repository in REPOSITORIES.values():
            _VERIFIER.verify_signature(metadata[repository["inReleaseFile"]], keyring_path, gpgv)


def _deterministic_tar(files: dict[str, bytes], descriptor: dict) -> bytes:
    all_files = dict(files)
    all_files["source-snapshot.json"] = _VERIFIER.canonical_json(descriptor)
    output = io.BytesIO()
    with gzip.GzipFile(fileobj=output, mode="wb", filename="", mtime=0, compresslevel=9) as compressed:
        with tarfile.open(fileobj=compressed, mode="w|", format=tarfile.USTAR_FORMAT) as archive:
            for name, payload in sorted(all_files.items(), key=lambda row: row[0].encode("utf-8")):
                member = tarfile.TarInfo(name)
                member.size = len(payload)
                member.mode = 0o644
                member.uid = member.gid = 0
                member.uname = member.gname = ""
                member.mtime = 0
                archive.addfile(member, io.BytesIO(payload))
    result = output.getvalue()
    if not result or len(result) > MAX_OUTPUT_BYTES:
        raise ValueError("generated source evidence archive is empty or exceeds the 256 MiB bound")
    return result


def build_snapshot(manifest_path: Path, keyring_path: Path, output_path: Path, *,
                   offline_directory: Path | None = None, gpgv: str = "gpgv") -> dict:
    manifest, manifest_raw = _VERIFIER.load_manifest(manifest_path)
    keyring = _safe_input(keyring_path, 4 * 1024 * 1024, "Ubuntu archive keyring")
    if _sha256(keyring) != _VERIFIER.UBUNTU_ARCHIVE_KEYRING_SHA256:
        raise ValueError("Ubuntu archive keyring does not match the pinned trust-root SHA-256")
    # The verifier contract requires each pinned repository to carry at least
    # one signed Packages index. `main` is always included; `universe` is added
    # where manifest packages require it.
    for package in manifest["packages"]:
        _package_source(package)
    metadata = (_read_offline_metadata(offline_directory, keyring) if offline_directory is not None
                else _read_online_metadata(keyring))
    if len(metadata) + 1 > _VERIFIER.MAX_MEMBERS or sum(map(len, metadata.values())) > _VERIFIER.MAX_EXPANDED_BYTES:
        raise ValueError("Ubuntu source metadata exceeds the evidence member or expanded-byte bound")
    _verify_metadata_signatures(metadata, keyring, gpgv)
    descriptor = _build_descriptor(manifest, manifest_raw, metadata)
    # `_deterministic_tar` has no ambient metadata: the descriptor is explicit and
    # all tar/gzip ownership, permissions, ordering and timestamps are fixed.
    archive_bytes = _deterministic_tar(metadata, descriptor)
    if not output_path.is_absolute() or not output_path.parent.is_dir():
        raise ValueError("source-evidence output must be an absolute new file in an existing directory")
    if output_path.exists() or output_path.is_symlink():
        raise ValueError("source-evidence output already exists; refusing replacement")
    import tempfile
    fd, stage_name = tempfile.mkstemp(prefix=output_path.name + ".", suffix=".tmp", dir=output_path.parent)
    try:
        with os.fdopen(fd, "wb") as stream:
            stream.write(archive_bytes)
            stream.flush()
            os.fsync(stream.fileno())
        # Validate the staged artifact before publishing it; validation failure
        # leaves the requested output path untouched.
        verified = _VERIFIER.verify_snapshot(Path(stage_name), manifest_path, gpgv)
        os.link(stage_name, output_path)
    finally:
        Path(stage_name).unlink(missing_ok=True)
    return {"status": "Generated", "verificationStatus": verified["status"],
            "snapshotPath": str(output_path), "snapshotSha256": _sha256(archive_bytes),
            "sourceSnapshotSha256": verified["sourceSnapshotSha256"],
            "packageManifestSha256": verified["packageManifestSha256"],
            "packageCount": verified["packageCount"], "repositoryCount": verified["repositoryCount"],
            "indexCount": verified["indexCount"], "bytes": len(archive_bytes)}


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--manifest", required=True, type=Path)
    parser.add_argument("--keyring", required=True, type=Path,
                        help="Ubuntu archive keyring whose SHA-256 is pinned in the verifier")
    parser.add_argument("--output", required=True, type=Path)
    parser.add_argument("--offline-directory", type=Path,
                        help="directory containing release.InRelease, security.InRelease, <source>.<main|universe>.Packages")
    parser.add_argument("--gpgv", default="gpgv")
    args = parser.parse_args()
    try:
        result = build_snapshot(args.manifest, args.keyring, args.output,
                                offline_directory=args.offline_directory, gpgv=args.gpgv)
        print(json.dumps(result, separators=(",", ":")))
        return 0
    except (OSError, ValueError, TypeError, KeyError, RuntimeError, URLError, HTTPError) as error:
        print(json.dumps({"status": "Refused", "code": "CWHLS4010", "message": str(error)},
                         separators=(",", ":")), file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
