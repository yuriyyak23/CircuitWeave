import hashlib
import importlib.util
import io
import json
import os
from pathlib import Path
import platform
import shutil
import tarfile
import tempfile
import unittest
from unittest import mock


SCRIPT = Path(__file__).resolve().parents[2] / "tools/linux/verify-csharp-hls-route-system-runtime-source.py"
SPEC = importlib.util.spec_from_file_location("route_system_source_verifier", SCRIPT)
verifier = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(verifier)

REAL_EVIDENCE = Path("/home/yuriy/cw-hls-handoff-20261130/system-runtime-source-evidence-resolute-r2.tar.gz")
REAL_MANIFEST = Path(__file__).resolve().parents[2] / "tools/linux/pins/csharp-hls-route-system-runtime-inputs.ubuntu-26.04.v1.json"


def sha(raw):
    return hashlib.sha256(raw).hexdigest()


def compact(value):
    return json.dumps(value, ensure_ascii=False, sort_keys=True, separators=(",", ":")).encode("utf-8")


def signed_release(index_rows):
    rows = "".join(f" {index_sha} {len(payload)} {index_path}\n"
                    for index_sha, payload, index_path in index_rows)
    return ("-----BEGIN PGP SIGNED MESSAGE-----\nHash: SHA256\n\nOrigin: Ubuntu\nSHA256:\n" + rows +
            "-----BEGIN PGP SIGNATURE-----\n\nfake-signature-for-mocked-gpgv\n-----END PGP SIGNATURE-----\n").encode()


def make_fixture(keyring):
    package_sha = "a" * 64
    filename = "pool/main/d/demo/demo_1_amd64.deb"
    index = (f"Package: demo\nVersion: 1\nArchitecture: amd64\nFilename: {filename}\nSHA256: {package_sha}\n\n").encode()
    index_hash = sha(index)
    release_index_path = "main/binary-amd64/Packages"
    security_index_path = "main/binary-amd64/Packages"
    release = signed_release([(index_hash, index, release_index_path)])
    security = signed_release([(index_hash, index, security_index_path)])
    content = {
        "metadata/release.InRelease": release,
        "metadata/release.main.binary-amd64.Packages": index,
        "metadata/security.InRelease": security,
        "metadata/security.main.binary-amd64.Packages": index,
        "metadata/ubuntu-archive-keyring.gpg": keyring,
    }
    file_rows = [{"bytes": len(value), "path": name, "sha256": sha(value)}
                 for name, value in sorted(content.items(), key=lambda pair: pair[0].encode())]
    manifest = {"schema": verifier.MANIFEST_SCHEMA, "distribution": "ubuntu", "release": "26.04",
                "architecture": "amd64", "packages": [{"name": "demo", "version": "1",
                "architecture": "amd64", "fileName": "demo_1_amd64.deb",
                "url": "https://archive.ubuntu.com/ubuntu/" + filename, "sha256": package_sha}]}
    manifest_raw = compact(manifest)
    descriptor = {
        "architecture": "amd64", "distribution": "ubuntu", "files": file_rows,
        "packageBindings": [{"architecture": "amd64", "archiveSha256": package_sha,
            "filename": filename, "indexPath": release_index_path, "name": "demo",
            "sourceId": "release", "version": "1"}],
        "packageManifestSha256": sha(manifest_raw), "release": "26.04",
        "repositories": [
            {"baseUri": "https://archive.ubuntu.com/ubuntu", "inReleaseFile": "metadata/release.InRelease",
             "inReleaseSha256": sha(release), "indexes": [{"bytes": len(index),
             "file": "metadata/release.main.binary-amd64.Packages", "path": release_index_path,
             "sha256": index_hash}], "signerFingerprint": verifier.UBUNTU_ARCHIVE_FINGERPRINT,
             "sourceId": "release", "suite": "resolute"},
            {"baseUri": "https://security.ubuntu.com/ubuntu", "inReleaseFile": "metadata/security.InRelease",
             "inReleaseSha256": sha(security), "indexes": [{"bytes": len(index),
             "file": "metadata/security.main.binary-amd64.Packages", "path": security_index_path,
             "sha256": index_hash}], "signerFingerprint": verifier.UBUNTU_ARCHIVE_FINGERPRINT,
             "sourceId": "security", "suite": "resolute-security"}],
        "schema": verifier.SNAPSHOT_SCHEMA,
        "sourceSnapshotSha256": sha(compact(file_rows)),
        "trustedKeyring": {"file": "metadata/ubuntu-archive-keyring.gpg",
            "fingerprints": [verifier.UBUNTU_ARCHIVE_FINGERPRINT], "sha256": sha(keyring)},
    }
    content["source-snapshot.json"] = compact(descriptor)
    output = io.BytesIO()
    with tarfile.open(fileobj=output, mode="w:gz") as archive:
        for name, payload in sorted(content.items()):
            info = tarfile.TarInfo(name)
            info.size = len(payload)
            archive.addfile(info, io.BytesIO(payload))
    return output.getvalue(), manifest_raw, descriptor, content


class SourceEvidenceVerifierTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name)
        self.snapshot = self.root / "source.tar.gz"
        self.manifest = self.root / "manifest.json"
        self.keyring = b"synthetic-keyring-for-mocked-gpgv"
        self.tar_bytes, self.manifest_bytes, self.descriptor, self.content = make_fixture(self.keyring)
        self.snapshot.write_bytes(self.tar_bytes)
        self.manifest.write_bytes(self.manifest_bytes)

    def tearDown(self):
        self.temp.cleanup()

    def verify_synthetic(self):
        with mock.patch.object(verifier, "UBUNTU_ARCHIVE_KEYRING_SHA256", sha(self.keyring)), \
             mock.patch.object(verifier.subprocess, "run", side_effect=self.fake_gpgv):
            return verifier.verify_snapshot(self.snapshot, self.manifest, "gpgv")

    def make_route_fixture(self):
        route_container = self.root / "installed-route"
        root = route_container / "runtime"
        system_root = root / "provenance/system-runtime"
        system_root.mkdir(parents=True)
        manifest_path = system_root / "inputs.v1.json"
        snapshot_path = system_root / "source-evidence.tar.gz"
        manifest_path.write_bytes(self.manifest_bytes)
        snapshot_path.write_bytes(self.tar_bytes)
        receipt_path = system_root / "acquisition-receipt.json"
        system_lock_path = system_root / "system-lock.json"
        inventory_path = system_root / "package-file-inventory.v1.json"
        receipt = {
            "schema": "circuitweave.csharp-hls-route-system-runtime-acquisition/v9",
            "manifestSha256": sha(self.manifest_bytes), "sourceEvidenceSha256": sha(self.tar_bytes),
            "sourceSnapshotSha256": self.descriptor["sourceSnapshotSha256"],
            "treeSha256": "d" * 64, "repositorySignerFingerprint": verifier.UBUNTU_ARCHIVE_FINGERPRINT,
            "distribution": "ubuntu", "release": "26.04", "architecture": "amd64",
        }
        receipt_path.write_bytes(compact(receipt))
        system_lock_path.write_bytes(b"[]")
        inventory_path.write_bytes(b"{}")
        paths = {
            "manifestPath": "provenance/system-runtime/inputs.v1.json",
            "sourceEvidencePath": "provenance/system-runtime/source-evidence.tar.gz",
            "receiptPath": "provenance/system-runtime/acquisition-receipt.json",
            "lockPath": "provenance/system-runtime/system-lock.json",
            "packageFileInventoryPath": "provenance/system-runtime/package-file-inventory.v1.json",
        }
        artifacts = {
            paths["manifestPath"]: (manifest_path, "manifestSha256"),
            paths["sourceEvidencePath"]: (snapshot_path, "sourceEvidenceSha256"),
            paths["receiptPath"]: (receipt_path, "receiptSha256"),
            paths["lockPath"]: (system_lock_path, "lockSha256"),
            paths["packageFileInventoryPath"]: (inventory_path, "packageFileInventorySha256"),
        }
        system = {
            "lockSha256": sha(system_lock_path.read_bytes()), "manifestSha256": sha(self.manifest_bytes),
            "receiptSha256": sha(receipt_path.read_bytes()), "treeSha256": "d" * 64,
            "distribution": "ubuntu", "release": "26.04", "architecture": "amd64",
            "sourceEvidenceSha256": sha(self.tar_bytes), "sourceSnapshotSha256": self.descriptor["sourceSnapshotSha256"],
            "repositorySignerFingerprint": verifier.UBUNTU_ARCHIVE_FINGERPRINT,
            "packageFileInventorySha256": sha(inventory_path.read_bytes()), **paths,
        }
        rows = []
        for relative, (path, sha_field) in artifacts.items():
            raw = path.read_bytes()
            rows.append({"path": relative, "bytes": len(raw), "sha256": sha(raw), "executable": False})
        route_lock = {
            "schema": "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v9",
            "runtime": "csharp-hls-generator-route-runtime", "rid": "linux-x64",
            "sourceHead": "a" * 40, "sourceSnapshotSha256": "b" * 64,
            "producerImageSha256": "c" * 64,
            "components": {"core": {}, "capture": {}, "system": system, "python": {}, "cgroupHelper": {}},
            "fileCount": len(rows), "totalBytes": sum(row["bytes"] for row in rows),
            "files": rows, "pathEncoding": "percent-utf8-upper-hex-v1",
        }
        route_lock_raw = compact(route_lock)
        (route_container / "csharp-hls-generator-route-runtime-lock.json").write_bytes(route_lock_raw)
        return root, snapshot_path, manifest_path, sha(route_lock_raw)

    @staticmethod
    def fake_gpgv(args, **kwargs):
        if "--keyring" not in args:
            raise AssertionError("gpgv did not receive the verified keyring")
        return type("Result", (), {"returncode": 0,
            "stdout": ("[GNUPG:] VALIDSIG " + verifier.UBUNTU_ARCHIVE_FINGERPRINT + " 20261130 0 4 0 1 10 00 " +
                       verifier.UBUNTU_ARCHIVE_FINGERPRINT + "\n").encode(), "stderr": b""})()

    def write_bundle(self, content, descriptor=None, directory_members=()):
        descriptor = descriptor or self.descriptor
        members = dict(content)
        members["source-snapshot.json"] = compact(descriptor)
        with tarfile.open(self.snapshot, mode="w:gz") as archive:
            for name in directory_members:
                info = tarfile.TarInfo(name)
                info.type = tarfile.DIRTYPE
                archive.addfile(info)
            for name, payload in sorted(members.items()):
                info = tarfile.TarInfo(name)
                info.size = len(payload)
                archive.addfile(info, io.BytesIO(payload))

    def test_synthetic_valid_signed_index_bindings(self):
        result = self.verify_synthetic()
        self.assertEqual("Verified", result["status"])
        self.assertEqual(1, result["packageCount"])

    def test_accepts_explicit_archive_directory_with_indexed_children(self):
        self.write_bundle(self.content, directory_members=("metadata/",))
        result = self.verify_synthetic()
        self.assertEqual("Verified", result["status"])
        self.assertEqual(1, result["packageCount"])

    def test_rejects_unbound_explicit_archive_directory(self):
        self.write_bundle(self.content, directory_members=("metadata/unbound/",))
        with self.assertRaisesRegex(ValueError, "unbound directory"):
            verifier.read_source_archive(self.snapshot)

    def test_rejects_directory_file_path_collision(self):
        self.write_bundle(self.content, directory_members=("metadata/release.InRelease/",))
        with self.assertRaisesRegex(ValueError, "duplicate members"):
            verifier.read_source_archive(self.snapshot)

    def test_rejects_extra_tar_member_and_tar_symlink(self):
        extra = dict(self.content)
        extra["metadata/unbound"] = b"extra"
        self.write_bundle(extra)
        with self.assertRaisesRegex(ValueError, "outside its exact inventory"):
            self.verify_synthetic()

        with tarfile.open(self.snapshot, mode="w:gz") as archive:
            info = tarfile.TarInfo("metadata/escape")
            info.type = tarfile.SYMTYPE
            info.linkname = "../../outside"
            archive.addfile(info)
        with self.assertRaisesRegex(ValueError, "regular files only"):
            verifier.read_source_archive(self.snapshot)

    def test_source_paths_are_canonical_before_path_normalization(self):
        self.assertEqual("metadata/release.InRelease", verifier.safe_member_name("metadata/release.InRelease"))
        self.assertEqual("metadata/", verifier.safe_member_name(
            "metadata/", allow_directory_trailing_slash=True))
        for alias in ("metadata//release.InRelease", "metadata/./release.InRelease",
                      "metadata/release.InRelease/"):
            with self.subTest(alias=alias), self.assertRaisesRegex(ValueError, "canonical|unsafe"):
                verifier.safe_member_name(alias)

        aliased_content = dict(self.content)
        payload = aliased_content.pop("metadata/release.InRelease")
        aliased_content["metadata//release.InRelease"] = payload
        self.write_bundle(aliased_content)
        with self.assertRaisesRegex(ValueError, "canonical|unsafe"):
            verifier.read_source_archive(self.snapshot)

        descriptor = json.loads(compact(self.descriptor))
        descriptor["files"][0]["path"] = "metadata/./release.InRelease"
        descriptor["sourceSnapshotSha256"] = sha(compact(descriptor["files"]))
        self.write_bundle(self.content, descriptor)
        with self.assertRaisesRegex(ValueError, "canonical|unsafe"):
            self.verify_synthetic()

    def test_rejects_manifest_and_metadata_tampering(self):
        changed = json.loads(self.manifest_bytes)
        changed["packages"][0]["sha256"] = "b" * 64
        self.manifest.write_bytes(compact(changed))
        with self.assertRaisesRegex(ValueError, "does not bind"):
            self.verify_synthetic()
        self.manifest.write_bytes(self.manifest_bytes)

        descriptor = json.loads(compact(self.descriptor))
        descriptor["trustedKeyring"]["fingerprints"] = ["0" * 40]
        self.write_bundle(self.content, descriptor)
        with self.assertRaisesRegex(ValueError, "fingerprint is not the pinned"):
            self.verify_synthetic()

    def test_rejects_unsigned_index_hash_and_package_stanza_mismatch(self):
        descriptor = json.loads(compact(self.descriptor))
        descriptor["repositories"][0]["indexes"][0]["sha256"] = "0" * 64
        self.write_bundle(self.content, descriptor)
        with self.assertRaisesRegex(ValueError, "signed InRelease SHA256 row"):
            self.verify_synthetic()

        descriptor = json.loads(compact(self.descriptor))
        descriptor["packageBindings"][0]["filename"] = "pool/main/d/demo/other.deb"
        self.write_bundle(self.content, descriptor)
        with self.assertRaisesRegex(ValueError, "signed Packages stanza"):
            self.verify_synthetic()

    def test_keyring_hash_is_external_trust_pin(self):
        self.assertEqual("80a36b0a6de2f69f49d2df75ef473ccde121e9e190b9ea01d20a4f63778d5c31",
                         verifier.UBUNTU_ARCHIVE_KEYRING_SHA256)

    def test_route_binding_joins_external_lock_and_all_system_component_files(self):
        root, snapshot, manifest, route_lock_sha = self.make_route_fixture()
        with mock.patch.object(verifier, "UBUNTU_ARCHIVE_KEYRING_SHA256", sha(self.keyring)), \
             mock.patch.object(verifier.subprocess, "run", side_effect=self.fake_gpgv):
            source_result = verifier.verify_snapshot(snapshot, manifest, "gpgv")
        result = verifier.verify_route_binding(root, route_lock_sha, snapshot, manifest, source_result)
        self.assertEqual("Verified", result["status"])
        self.assertEqual(route_lock_sha, result["routeLockSha256"])
        self.assertEqual(5, result["boundArtifactCount"])

    def test_route_binding_rejects_stale_route_lock_pin(self):
        root, snapshot, manifest, route_lock_sha = self.make_route_fixture()
        source_result = {"packageManifestSha256": sha(self.manifest_bytes),
                         "sourceSnapshotSha256": self.descriptor["sourceSnapshotSha256"]}
        with self.assertRaisesRegex(ValueError, "external SHA-256 pin"):
            verifier.verify_route_binding(root, "0" * 64, snapshot, manifest, source_result)

        route_lock = root.parent / "csharp-hls-generator-route-runtime-lock.json"
        route_lock.write_bytes(route_lock.read_bytes() + b" ")
        with self.assertRaisesRegex(ValueError, "external SHA-256 pin"):
            verifier.verify_route_binding(root, route_lock_sha, snapshot, manifest, source_result)

    def test_route_binding_rejects_component_bytes_changed_after_lock(self):
        root, snapshot, manifest, route_lock_sha = self.make_route_fixture()
        source_result = {"packageManifestSha256": sha(self.manifest_bytes),
                         "sourceSnapshotSha256": self.descriptor["sourceSnapshotSha256"]}
        manifest.write_bytes(manifest.read_bytes() + b" ")
        with self.assertRaisesRegex(ValueError, "route lock, system component and file bytes"):
            verifier.verify_route_binding(root, route_lock_sha, snapshot, manifest, source_result)

    @unittest.skipUnless(platform.system() == "Linux" and REAL_EVIDENCE.is_file() and REAL_MANIFEST.is_file()
                         and shutil.which("gpgv"), "real WSL Ubuntu evidence is not mounted in this environment")
    def test_real_ubuntu_26_04_snapshot_verifies(self):
        result = verifier.verify_snapshot(REAL_EVIDENCE, REAL_MANIFEST, shutil.which("gpgv"))
        self.assertEqual("Verified", result["status"])
        self.assertEqual("fb323acf596b0ba8197bf4c9d355be5b0b63aee7fc8728045e86c773358af41c",
                         result["sourceSnapshotSha256"])
        self.assertEqual(35, result["packageCount"])


if __name__ == "__main__":
    unittest.main()
