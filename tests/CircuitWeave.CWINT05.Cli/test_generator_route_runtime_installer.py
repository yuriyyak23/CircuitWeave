import hashlib
import importlib.util
import json
import os
from pathlib import Path
import subprocess
import stat
import sys
import tempfile
import unittest
from unittest import mock


SCRIPT = Path(__file__).resolve().parents[2] / "tools/linux/install-csharp-hls-generator-route-runtime.py"
SPEC = importlib.util.spec_from_file_location("route_runtime_installer", SCRIPT)
installer = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(installer)


def sha(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


class GeneratorRouteRuntimeInstallerTests(unittest.TestCase):
    def make_bundle(self, root: Path):
        runtime = root / "input/runtime"
        payloads = {"core/CircuitWeave.Cli.dll": b"producer-image", "usr/bin/python3": b"python"}
        rows = []
        for relative, content in payloads.items():
            path = runtime / relative
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(content)
            rows.append({"path": relative, "bytes": len(content), "sha256": sha(content),
                         "executable": relative == "usr/bin/python3"})
        rows.sort(key=lambda row: row["path"].encode("utf-8"))
        lock = {"schema": "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v1",
                "runtime": "csharp-hls-generator-route-runtime", "rid": "linux-x64",
                "sourceSnapshotSha256": "a" * 64, "fileCount": len(rows),
                "totalBytes": sum(row["bytes"] for row in rows), "files": rows}
        lock_path = root / "input/lock.json"
        lock_path.write_text(json.dumps(lock, separators=(",", ":")), encoding="utf-8")
        return runtime, lock_path, sha(lock_path.read_bytes())

    def invoke(self, runtime, lock, lock_sha, destination):
        return subprocess.run([sys.executable, str(SCRIPT), "--runtime-dir", str(runtime),
                               "--lock-file", str(lock), "--lock-sha256", lock_sha,
                               "--install-dir", str(destination)], capture_output=True, text=True)

    def test_installs_multifile_closure_after_external_pin_validation(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            runtime, lock, lock_sha = self.make_bundle(root)
            destination = root / "installed"
            result = self.invoke(runtime, lock, lock_sha, destination)
            self.assertEqual(result.returncode, 0, result.stderr)
            summary = json.loads(result.stdout)
            self.assertEqual(summary["status"], "Installed")
            self.assertEqual(summary["fileCount"], 2)
            self.assertEqual((destination / "runtime/core/CircuitWeave.Cli.dll").read_bytes(), b"producer-image")
            if os.name != "nt":
                self.assertTrue((destination / "runtime/usr/bin/python3").stat().st_mode & 0o111)
            self.assertEqual(sha((destination / "csharp-hls-generator-route-runtime-lock.json").read_bytes()), lock_sha)

    def test_refuses_lock_pin_mismatch_and_tampered_or_unlisted_runtime_files(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            runtime, lock, lock_sha = self.make_bundle(root)
            mismatch = self.invoke(runtime, lock, "0" * 64, root / "wrong-pin")
            self.assertEqual(mismatch.returncode, 2)
            self.assertFalse((root / "wrong-pin").exists())

            (runtime / "core/CircuitWeave.Cli.dll").write_bytes(b"tampered")
            tampered = self.invoke(runtime, lock, lock_sha, root / "tampered")
            self.assertEqual(tampered.returncode, 2)
            self.assertFalse((root / "tampered").exists())

            (runtime / "core/CircuitWeave.Cli.dll").write_bytes(b"producer-image")
            (runtime / "extra.bin").write_bytes(b"unlisted")
            extra = self.invoke(runtime, lock, lock_sha, root / "extra")
            self.assertEqual(extra.returncode, 2)
            self.assertFalse((root / "extra").exists())

    def test_refuses_symlink_roots_and_never_replaces_an_existing_empty_destination(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            runtime, lock, lock_sha = self.make_bundle(root)
            destination = root / "occupied"
            destination.mkdir()
            linked_runtime, linked_lock = root / "runtime-link", root / "lock-link"
            try:
                linked_runtime.symlink_to(runtime, target_is_directory=True)
                linked_lock.symlink_to(lock)
            except (OSError, NotImplementedError):
                self.skipTest("symlink creation is unavailable on this host")

            for runtime_arg, lock_arg, name in ((linked_runtime, lock, "runtime-link"),
                                                (runtime, linked_lock, "lock-link")):
                rejected_destination = root / f"out-{name}"
                result = self.invoke(runtime_arg, lock_arg, lock_sha, rejected_destination)
                self.assertEqual(result.returncode, 2)
                self.assertFalse(rejected_destination.exists())

            stage = root / "stage"
            stage.mkdir()
            (stage / "sentinel").write_bytes(b"preserve")
            with self.assertRaises(OSError):
                installer.rename_noreplace(stage, destination)
            self.assertEqual((destination / "sentinel").exists(), False)
            self.assertEqual((stage / "sentinel").read_bytes(), b"preserve")

            already_there = self.invoke(runtime, lock, lock_sha, destination)
            self.assertEqual(already_there.returncode, 2)
            self.assertTrue(destination.is_dir())

    def test_path_guard_rejects_symlink_components_without_host_symlink_support(self):
        with tempfile.TemporaryDirectory() as temporary:
            target = Path(temporary) / "runtime"
            target.mkdir()
            real_lstat = Path.lstat

            def lstat_with_symlink(path):
                if path == target:
                    return type("Info", (), {"st_mode": stat.S_IFLNK, "st_file_attributes": 0})()
                return real_lstat(path)

            with mock.patch.object(Path, "lstat", lstat_with_symlink):
                with self.assertRaisesRegex(ValueError, "symlink or reparse point"):
                    installer.require_no_symlink_components(target, "runtime")


if __name__ == "__main__":
    unittest.main()
