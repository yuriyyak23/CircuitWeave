import importlib.util
import io
import hashlib
import json
import os
import tarfile
import tempfile
import unittest
from unittest import mock
from pathlib import Path


SCRIPT = Path(__file__).resolve().parents[2] / "tools" / "linux" / "acquire-csharp-hls-capture-runtime.py"
spec = importlib.util.spec_from_file_location("capture_acquirer", SCRIPT)
acquirer = importlib.util.module_from_spec(spec)
spec.loader.exec_module(acquirer)
PUBLISH_SCRIPT = Path(__file__).resolve().parents[2] / "tools" / "linux" / "publish-csharp-hls-capture-runtime.py"
publish_spec = importlib.util.spec_from_file_location("capture_publisher", PUBLISH_SCRIPT)
publisher = importlib.util.module_from_spec(publish_spec)
publish_spec.loader.exec_module(publisher)


def archive(path: Path, name: str, kind: bytes = tarfile.REGTYPE, link: str = "") -> None:
    with tarfile.open(path, "w:gz") as tar:
        item = tarfile.TarInfo(name)
        item.type = kind
        item.linkname = link
        if kind == tarfile.REGTYPE:
            item.size = 1
            tar.addfile(item, io.BytesIO(b"x"))
        else:
            tar.addfile(item)


class CaptureAcquisitionTests(unittest.TestCase):
    def test_extracts_regular_file(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            source, target = root / "ok.tar.gz", root / "out"
            archive(source, "sdk/file")
            count, size = acquirer.safe_extract(source, target, "")
            self.assertEqual((count, size), (1, 1))
            self.assertEqual((target / "sdk/file").read_bytes(), b"x")

    def test_rejects_path_traversal(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            source = root / "escape.tar.gz"
            archive(source, "../outside")
            with self.assertRaisesRegex(RuntimeError, "unsafe archive path"):
                acquirer.safe_extract(source, root / "out", "")

    def test_rejects_escaping_symlink(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            source, target = root / "link.tar.gz", root / "out"
            with tarfile.open(source, "w:gz") as tar:
                item = tarfile.TarInfo("sdk/link")
                item.type = tarfile.SYMTYPE
                item.linkname = "../../outside"
                tar.addfile(item)
            with self.assertRaises((RuntimeError, OSError)):
                acquirer.safe_extract(source, target, "")

    @unittest.skipIf(os.name == "nt", "Windows symlink privileges are not required for the Linux archive acquirer")
    def test_accepts_internal_file_symlink(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            source, target = root / "internal-link.tar.gz", root / "out"
            with tarfile.open(source, "w:gz") as tar:
                item = tarfile.TarInfo("sdk/data")
                item.size = 1
                tar.addfile(item, io.BytesIO(b"x"))
                link = tarfile.TarInfo("sdk/alias")
                link.type = tarfile.SYMTYPE
                link.linkname = "data"
                tar.addfile(link)
            acquirer.safe_extract(source, target, "")
            self.assertEqual((target / "sdk/alias").read_bytes(), b"x")

    def test_rolls_back_sdk_if_receipt_publish_fails(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            stage, installed = root / "stage", root / "installed"
            receipt_temp, receipt = root / "receipt.partial", root / "receipt.json"
            stage.mkdir()
            (stage / "dotnet").write_bytes(b"runtime")
            receipt_temp.write_text("{}", encoding="utf-8")
            with mock.patch.object(acquirer.os, "link", side_effect=OSError("simulated publish failure")):
                with self.assertRaisesRegex(OSError, "simulated publish failure"):
                    acquirer.publish_install(stage, installed, receipt_temp, receipt)
            self.assertFalse(installed.exists())
            self.assertFalse(receipt.exists())
            self.assertFalse(receipt_temp.exists())

    def test_rejects_wrong_archive_hash(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            path = root / "archive.tar.gz"
            path.write_bytes(b"wrong")
            item = {"fileName": path.name, "sha512": "0" * 128}
            with self.assertRaisesRegex(RuntimeError, "SHA-512 mismatch"):
                acquirer.obtain(item, root, True)

    def test_publisher_requires_receipt_for_exact_acquired_tree(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            sdk = root / "dotnet"
            sdk.mkdir()
            (sdk / "dotnet").write_bytes(b"runtime")
            tree_sha, count, total = acquirer.tree_identity(sdk)
            manifest = PUBLISH_SCRIPT.parent / "pins" / "csharp-hls-capture-runtime-inputs.v1.json"
            pinned_archives = json.loads(manifest.read_text(encoding="utf-8"))["archives"]
            receipt = root / "receipt.json"
            receipt.write_text(json.dumps({
                "schema": "circuitweave.csharp-hls-capture-runtime-acquisition/v2",
                "manifestSha256": hashlib.sha256(manifest.read_bytes()).hexdigest(),
                "treeSha256": tree_sha,
                "fileCount": count, "totalBytes": total,
                "archives": [{"fileName": item["fileName"], "sha512": item["sha512"],
                              "memberCount": 1, "expandedBytes": 1} for item in pinned_archives]
            }), encoding="utf-8")
            actual, receipt_sha = publisher.read_acquisition_receipt(receipt, sdk.resolve())
            self.assertEqual(actual["treeSha256"], tree_sha)
            self.assertEqual(receipt_sha, hashlib.sha256(receipt.read_bytes()).hexdigest())
            (sdk / "dotnet").write_bytes(b"changed")
            with self.assertRaisesRegex(RuntimeError, "tree identity differs"):
                publisher.read_acquisition_receipt(receipt, sdk.resolve())

    @unittest.skipIf(os.name == "nt", "the pinned runtime is Linux and its internal symlink closure is checked in WSL")
    def test_acquirer_and_publisher_tree_identity_agree_after_symlink_flattening(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp) / "dotnet"
            root.mkdir()
            (root / "target").write_bytes(b"runtime")
            (root / "alias").symlink_to("target")
            acquired = acquirer.tree_identity(root)
            packaged = publisher.acquisition_tree_identity(root.resolve())
            self.assertEqual(acquired, packaged)


if __name__ == "__main__":
    unittest.main()
