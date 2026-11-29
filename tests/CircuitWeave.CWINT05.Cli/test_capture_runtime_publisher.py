import importlib.util
from pathlib import Path
import shutil
import tempfile
import unittest


SCRIPT = Path(__file__).resolve().parents[2] / "tools" / "linux" / "publish-csharp-hls-capture-runtime.py"
SPEC = importlib.util.spec_from_file_location("capture_runtime_publisher", SCRIPT)
assert SPEC is not None and SPEC.loader is not None
PUBLISHER = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(PUBLISHER)


class CaptureRuntimePublisherLinkTests(unittest.TestCase):
    def test_internal_file_alias_can_be_flattened(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary) / "source"
            (root / "sdk").mkdir(parents=True)
            (root / "sdk" / "target.dll").write_bytes(b"pinned")
            (root / "sdk" / "alias.dll").symlink_to("target.dll")

            PUBLISHER.validate_source_links(root.resolve())
            output = Path(temporary) / "copy"
            shutil.copytree(root, output, symlinks=False)
            alias = output / "sdk" / "alias.dll"
            self.assertFalse(alias.is_symlink())
            self.assertEqual(alias.read_bytes(), b"pinned")

    def test_escaping_file_alias_is_refused(self):
        with tempfile.TemporaryDirectory() as temporary:
            parent = Path(temporary)
            root = parent / "source"
            root.mkdir()
            outside = parent / "outside.dll"
            outside.write_bytes(b"outside")
            (root / "alias.dll").symlink_to(outside)

            with self.assertRaisesRegex(RuntimeError, "escapes its root"):
                PUBLISHER.validate_source_links(root.resolve())

    def test_directory_alias_is_refused(self):
        with tempfile.TemporaryDirectory() as temporary:
            parent = Path(temporary)
            root = parent / "source"
            root.mkdir()
            target = root / "real"
            target.mkdir()
            (root / "alias").symlink_to(target, target_is_directory=True)

            with self.assertRaisesRegex(RuntimeError, "directory symlink"):
                PUBLISHER.validate_source_links(root.resolve())

    def test_zero_length_sdk_file_is_pinned(self):
        with tempfile.TemporaryDirectory() as temporary:
            empty = Path(temporary) / "useSharedDesignerContext.txt"
            empty.write_bytes(b"")
            entry = PUBLISHER.lock_file_entry(empty, "sdk/marker.txt")
            self.assertEqual(entry["bytes"], 0)
            self.assertEqual(entry["sha256"], "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855")


if __name__ == "__main__":
    unittest.main()
