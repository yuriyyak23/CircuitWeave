import hashlib
import importlib.util
import json
from pathlib import Path
import tempfile
import unittest
from unittest import mock


ROOT = Path(__file__).resolve().parents[2]
SCRIPT = ROOT / "tools" / "linux" / "lock-csharp-hls-route-system-runtime.py"
SPEC = importlib.util.spec_from_file_location("system_runtime_lock", SCRIPT)
LOCKER = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(LOCKER)


def sha(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def compact(value) -> bytes:
    return (json.dumps(value, ensure_ascii=False, separators=(",", ":")) + "\n").encode("utf-8")


class SystemRuntimeLockTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name)
        self.runtime = self.root / "runtime"
        self.runtime.mkdir()
        self.python_runtime = self.root / "python"
        self.python_runtime.mkdir()
        self.payload = b"verified package-owned file\n"
        self.python_bytes = b"python interpreter bytes"
        package_python = self.runtime / "usr/bin/python3"
        package_python.parent.mkdir(parents=True)
        package_python.write_bytes(self.python_bytes)
        python_path = self.python_runtime / "usr/bin/python3"
        python_path.parent.mkdir(parents=True)
        python_path.write_bytes(self.python_bytes)
        self.package_file = self.runtime / "usr/bin/demo"
        self.package_file.parent.mkdir(parents=True, exist_ok=True)
        self.package_file.write_bytes(self.payload)
        self.manifest = self.root / "manifest.json"
        self.source_evidence = self.root / "source-evidence.tar.gz"
        self.source_evidence.write_bytes(b"verified signed evidence bytes")
        self.output = self.root / "system-runtime.lock.json"
        self.manifest_doc = {
            "schema": "circuitweave.csharp-hls-route-system-runtime-inputs/v1",
            "distribution": "ubuntu", "release": "26.04", "architecture": "amd64",
            "packages": [{"name": "demo", "version": "1", "architecture": "amd64",
                "fileName": "demo_1_amd64.deb",
                "url": "https://archive.ubuntu.com/ubuntu/pool/main/d/demo/demo_1_amd64.deb",
                "sha256": "a" * 64}],
        }
        self.manifest_bytes = compact(self.manifest_doc)
        self.manifest.write_bytes(self.manifest_bytes)
        tree_sha, rows, total = LOCKER._PUBLISHER._ACQUIRER.tree_identity(self.runtime)
        package_row = {"name": "demo", "version": "1", "architecture": "amd64",
            "fileName": "demo_1_amd64.deb", "archiveSha256": "a" * 64,
            "fileCount": len(rows), "expandedBytes": total}
        receipt = {
            "schema": LOCKER._PUBLISHER._ACQUIRER.RECEIPT_SCHEMA_V9,
            "manifestSha256": sha(self.manifest_bytes), "distribution": "ubuntu", "release": "26.04",
            "architecture": "amd64", "dpkgDebVersion": "dpkg-deb test version",
            "treeSha256": tree_sha, "fileCount": len(rows), "totalBytes": total,
            "packages": [package_row], "omittedSymlinkCount": 0, "omittedSymlinks": [],
            "sourceEvidenceSha256": sha(self.source_evidence.read_bytes()),
            "sourceSnapshotSha256": "b" * 64,
            "repositorySignerFingerprint": LOCKER._PUBLISHER._SOURCE_VERIFIER.UBUNTU_ARCHIVE_FINGERPRINT,
        }
        (self.runtime / LOCKER._PUBLISHER._ACQUIRER.RECEIPT_FILENAME).write_bytes(compact(receipt))
        self.verified_source = {
            "status": "Verified", "sourceSnapshotSha256": "b" * 64,
            "packageManifestSha256": sha(self.manifest_bytes),
        }

    def tearDown(self):
        self.temp.cleanup()

    def publish(self):
        with mock.patch.object(LOCKER._PUBLISHER._SOURCE_VERIFIER, "verify_snapshot",
                               return_value=self.verified_source):
            return LOCKER.publish_lock(self.manifest, self.source_evidence, self.runtime, self.output,
                                       self.python_runtime)

    def test_positive_emits_publisher_compatible_byte_lock(self):
        result = self.publish()
        lock = json.loads(self.output.read_bytes())
        self.assertEqual("Published", result["status"])
        self.assertEqual([{"path": "usr/bin/demo", "length": len(self.payload),
                           "sha256": sha(self.payload)}], lock)
        self.assertEqual(1, result["fileCount"])
        self.assertEqual(len(self.payload), result["totalBytes"])
        self.assertEqual(sha(self.output.read_bytes()), result["lockSha256"])

    def test_portable_path_encoding_round_trips_package_posix_names(self):
        raw = "usr/lib/systemd/system/system-systemd\\x2dmute@0[Å]%name.slice"
        encoded = LOCKER._PUBLISHER.encode_portable_posix_path(raw)
        self.assertEqual("usr/lib/systemd/system/system-systemd%5Cx2dmute%400%5B%C3%85%5D%25name.slice", encoded)
        self.assertEqual(raw, LOCKER._PUBLISHER.decode_portable_posix_path(encoded))

    def test_portable_path_decoder_rejects_aliases_and_unsafe_components(self):
        for encoded in ("usr/bin/%", "usr/bin/%2f", "usr/bin/%2F", "usr/bin/%00",
                        "usr/bin/%41", "usr//bin/demo", "usr/../bin/demo", "usr/bin/raw@name"):
            with self.subTest(encoded=encoded), self.assertRaises(ValueError):
                LOCKER._PUBLISHER.decode_portable_posix_path(encoded)

    def test_exporter_encodes_actual_package_paths_and_keeps_package_bytes(self):
        raw = "usr/lib/systemd/system/system-systemd\\x2dmute@0[Å]%name.slice"
        path = self.runtime.joinpath(*raw.split("/"))
        path.parent.mkdir(parents=True, exist_ok=True)
        payload = b"literal POSIX filename bytes"
        path.write_bytes(payload)
        receipt_path = self.runtime / LOCKER._PUBLISHER._ACQUIRER.RECEIPT_FILENAME
        receipt = json.loads(receipt_path.read_bytes())
        receipt_path.unlink()
        tree_sha, inventory_rows, total = LOCKER._PUBLISHER._ACQUIRER.tree_identity(self.runtime)
        receipt["treeSha256"] = tree_sha
        receipt["fileCount"] = len(inventory_rows)
        receipt["totalBytes"] = total
        receipt["packages"][0]["fileCount"] = len(inventory_rows)
        receipt["packages"][0]["expandedBytes"] = total
        receipt_path.write_bytes(compact(receipt))

        result = self.publish()
        lock = json.loads(self.output.read_bytes())
        row = next(item for item in lock if item["path"].endswith("system-systemd%5Cx2dmute%400%5B%C3%85%5D%25name.slice"))
        self.assertEqual(raw, LOCKER._PUBLISHER.decode_portable_posix_path(row["path"]))
        self.assertEqual(len(payload), row["length"])
        self.assertEqual(sha(payload), row["sha256"])
        self.assertEqual(result["fileCount"], len(lock))

    def test_changed_acquired_file_refuses_without_output(self):
        self.package_file.write_bytes(b"tampered after acquisition")
        with self.assertRaisesRegex(ValueError, "does not match its receipt"):
            self.publish()
        self.assertFalse(self.output.exists())

    def test_extra_symlink_refuses_without_output(self):
        (self.runtime / "unexpected-link").symlink_to(self.package_file)
        with self.assertRaisesRegex(ValueError, "non-regular file"):
            self.publish()
        self.assertFalse(self.output.exists())

    def test_changed_source_evidence_refuses(self):
        self.source_evidence.write_bytes(b"different evidence")
        with self.assertRaisesRegex(ValueError, "source evidence pins"):
            self.publish()
        self.assertFalse(self.output.exists())

    def test_existing_output_is_never_replaced(self):
        self.output.write_bytes(b"prior lock")
        with self.assertRaisesRegex(ValueError, "already exists"):
            self.publish()
        self.assertEqual(b"prior lock", self.output.read_bytes())


if __name__ == "__main__":
    unittest.main()
