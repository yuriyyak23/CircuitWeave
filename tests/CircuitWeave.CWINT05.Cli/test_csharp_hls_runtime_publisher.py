import hashlib
import importlib.util
import json
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest import mock


SCRIPT = Path(__file__).resolve().parents[2] / "tools/linux/publish-csharp-hls-runtime.py"
SPEC = importlib.util.spec_from_file_location("core_runtime_publisher", SCRIPT)
publisher = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(publisher)


class CoreRuntimePublisherTests(unittest.TestCase):
    def test_selected_sdk_tree_is_hashed_and_wrong_version_refused(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            (root / "global.json").write_text(json.dumps({"sdk": {"version": "11.0.100"}}), encoding="utf-8")
            dotnet = root / "dotnet"
            dotnet.write_bytes(b"fake-dotnet-host")
            sdk = root / "sdk/11.0.100"
            (sdk / "Roslyn").mkdir(parents=True)
            (sdk / "Roslyn/csc.dll").write_bytes(b"compiler")

            with mock.patch.object(publisher.subprocess, "run",
                                   return_value=subprocess.CompletedProcess([], 0, "11.0.100\n", "")):
                toolchain = publisher.build_toolchain(root, str(dotnet))

            self.assertEqual(toolchain["sdkVersion"], "11.0.100")
            self.assertEqual(toolchain["sdkFileCount"], 1)
            self.assertEqual(toolchain["sdkTotalBytes"], len(b"compiler"))
            self.assertEqual(toolchain["sdkTreeSha256"], publisher.sdk_tree_identity(sdk)[0])
            with mock.patch.object(publisher.subprocess, "run",
                                   return_value=subprocess.CompletedProcess([], 0, "11.0.101\n", "")):
                with self.assertRaisesRegex(RuntimeError, "selected .NET SDK"):
                    publisher.build_toolchain(root, str(dotnet))

    def test_sdk_identity_binds_normalized_file_symlink_target(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            (root / "a.dll").write_bytes(b"same-target-bytes")
            (root / "b.dll").write_bytes(b"same-target-bytes")
            link = root / "localized.dll"
            try:
                link.symlink_to(root / "a.dll")
            except (OSError, NotImplementedError):
                self.skipTest("file symlink creation is unavailable on this host")

            first = publisher.sdk_tree_identity(root)[0]
            link.unlink()
            link.symlink_to(root / "b.dll")
            second = publisher.sdk_tree_identity(root)[0]
            self.assertNotEqual(first, second)


if __name__ == "__main__":
    unittest.main()
