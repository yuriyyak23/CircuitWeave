import hashlib
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest


SCRIPT = Path(__file__).resolve().parents[2] / "tools/linux/generate-csharp-hls-generator-route-profile.py"
INSTALLER = Path(__file__).resolve().parents[2] / "tools/linux/install-csharp-hls-generator-route-runtime.py"


def sha(data):
    return hashlib.sha256(data).hexdigest()


class GeneratorRouteProfileTests(unittest.TestCase):
    def make_inputs(self, root, v2=False):
        runtime = root / "runtime"
        paths = ["core/CircuitWeave.Cli", "core/CircuitWeave.Cli.dll", "core/tools/linux/run-csharp-hls-generator-route.py",
                 "core/tools/linux/run-csharp-hls-generator-observe.py", "capture/dotnet/dotnet",
                 "usr/bin/python3", "usr/bin/bwrap", "usr/bin/dash", "usr/bin/cw-cgroup-dir",
                 "usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2", "usr/lib/python3.14/os.py"]
        rows = []
        for index, name in enumerate(paths):
            target = runtime / name
            target.parent.mkdir(parents=True, exist_ok=True)
            data = f"file-{index}".encode()
            target.write_bytes(data)
            executable = name in {"capture/dotnet/dotnet", "usr/bin/python3", "usr/bin/bwrap", "usr/bin/dash",
                                  "usr/bin/cw-cgroup-dir", "usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2"}
            rows.append({"path": name, "bytes": len(data), "sha256": sha(data), "executable": executable})
        rows.sort(key=lambda row: row["path"].encode())
        lock = {"schema": "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v1",
                "runtime": "csharp-hls-generator-route-runtime", "rid": "linux-x64",
                "sourceSnapshotSha256": "a" * 64, "fileCount": len(rows),
                "totalBytes": sum(row["bytes"] for row in rows), "files": rows}
        if v2:
            core_rows = [row for row in rows if row["path"].startswith("core/")]
            inventory = "\n".join(row["path"][5:] + "\t" + str(row["bytes"]) + "\t" + row["sha256"]
                                  for row in sorted(core_rows, key=lambda row: row["path"][5:]))
            producer_image = sha(("circuitweave-csharp-hls-producer-image/v1\n" + "A" * 64 +
                                  "\n" + inventory + "\n").encode())
            python_paths = ["usr/bin/python3", "usr/lib/python3.14/os.py"]
            by_path = {row["path"]: row for row in rows}
            python_inventory = [{"path": path, "bytes": by_path[path]["bytes"], "sha256": by_path[path]["sha256"]}
                                for path in python_paths]
            lock.update({"schema": "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v2",
                         "sourceHead": "b" * 40, "producerImageSha256": producer_image,
                         "components": {
                             "core": {"lockSha256": "c" * 64, "sourceHead": "b" * 40,
                                      "sourceSnapshotSha256": "a" * 64},
                             "capture": {"lockSha256": "d" * 64, "sdkVersion": "11.0.100",
                                         "acquisitionReceiptSha256": "e" * 64, "manifestSha256": "f" * 64,
                                         "treeSha256": "1" * 64},
                             "system": {"lockSha256": "2" * 64},
                             "python": {"closureSha256": sha(json.dumps(python_inventory, separators=(",", ":")).encode()),
                                        "filePaths": python_paths}}})
        lock_path = root / "lock.json"
        lock_bytes = json.dumps(lock, separators=(",", ":")).encode()
        lock_path.write_bytes(lock_bytes)
        pins, key = root / "pins.json", root / "key.pub"
        pins.write_text("{}", encoding="utf-8")
        key.write_bytes(b"public-key")
        return runtime, lock_path, sha(lock_bytes), pins, key

    def command(self, root, args):
        return subprocess.run([sys.executable, str(SCRIPT), *args], capture_output=True, text=True)

    def required_args(self, root, runtime, lock, lock_sha, pins, key, output):
        return ["--runtime-dir", str(runtime), "--lock-file", str(lock), "--lock-sha256", lock_sha,
                "--host-pins", str(pins), "--trusted-public-key", str(key), "--signing-key-id", "key-1",
                "--distribution", "Ubuntu-24.04", "--cgroup-root-wsl", "/sys/fs/cgroup/circuitweave",
                "--work-root-wsl", "/var/lib/circuitweave/work", "--budget-directory-wsl",
                "/var/lib/circuitweave/budget", "--signing-key-wsl", "/etc/circuitweave/key",
                "--output", str(output)]

    def test_generates_profile_with_verified_bundle_and_explicit_host_pins(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            runtime, lock, lock_sha, pins, key = self.make_inputs(root)
            output = root / "profile.json"
            result = self.command(root, self.required_args(root, runtime, lock, lock_sha, pins, key, output))
            self.assertEqual(result.returncode, 0, result.stderr)
            profile = json.loads(output.read_text(encoding="utf-8"))
            self.assertEqual(profile["schema"], "circuitweave.studio.csharp-hls-generator-route-profile/v1")
            self.assertEqual(profile["runtimeLockSha256"], lock_sha)
            self.assertEqual(profile["runtimeSourceSnapshotSha256"], "a" * 64)
            self.assertEqual(profile["hostPinsSha256"], sha(pins.read_bytes()))
            self.assertEqual(profile["trustedPublicKeySha256"], sha(key.read_bytes()))

    def test_v2_profile_carries_source_head_and_producer_image_identity(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            runtime, lock, lock_sha, pins, key = self.make_inputs(root, v2=True)
            output = root / "profile-v2.json"
            result = self.command(root, self.required_args(root, runtime, lock, lock_sha, pins, key, output))
            self.assertEqual(result.returncode, 0, result.stderr)
            profile = json.loads(output.read_text(encoding="utf-8"))
            locked = json.loads(lock.read_text(encoding="utf-8"))
            self.assertEqual(profile["schema"], "circuitweave.studio.csharp-hls-generator-route-profile/v2")
            self.assertEqual(profile["sourceHead"], locked["sourceHead"])
            self.assertEqual(profile["producerImageSha256"], locked["producerImageSha256"])

    def test_v2_bundle_installs_then_generates_profile_with_same_lock_pin(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            runtime, lock, lock_sha, pins, key = self.make_inputs(root, v2=True)
            installed = root / "installed"
            install = subprocess.run([sys.executable, str(INSTALLER), "--runtime-dir", str(runtime),
                "--lock-file", str(lock), "--lock-sha256", lock_sha, "--install-dir", str(installed)],
                capture_output=True, text=True)
            self.assertEqual(install.returncode, 0, install.stderr)
            install_summary = json.loads(install.stdout)
            installed_runtime = installed / "runtime"
            installed_lock = installed / "csharp-hls-generator-route-runtime-lock.json"
            self.assertEqual(install_summary["lockFileSha256"], lock_sha)
            output = root / "installed-profile.json"
            result = self.command(root, self.required_args(root, installed_runtime, installed_lock,
                lock_sha, pins, key, output))
            self.assertEqual(result.returncode, 0, result.stderr)
            profile = json.loads(output.read_text(encoding="utf-8"))
            self.assertEqual(profile["schema"], "circuitweave.studio.csharp-hls-generator-route-profile/v2")
            self.assertEqual(profile["runtimeLockSha256"], lock_sha)
            self.assertEqual(profile["runtimeDirectory"], str(installed_runtime.resolve()))
            self.assertEqual(profile["sourceHead"], "b" * 40)

    def test_refuses_stale_lock_pin_missing_entrypoint_and_output_replacement(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            runtime, lock, lock_sha, pins, key = self.make_inputs(root)
            output = root / "profile.json"
            args = self.required_args(root, runtime, lock, "0" * 64, pins, key, output)
            self.assertEqual(self.command(root, args).returncode, 2)
            self.assertFalse(output.exists())
            (runtime / "core/CircuitWeave.Cli.dll").write_bytes(b"changed")
            args = self.required_args(root, runtime, lock, lock_sha, pins, key, output)
            self.assertEqual(self.command(root, args).returncode, 2)
            self.assertFalse(output.exists())
            # Restore pinned bytes and verify profiles are never silently replaced.
            (runtime / "core/CircuitWeave.Cli.dll").write_bytes(b"file-0")
            output.write_text("keep", encoding="utf-8")
            result = self.command(root, self.required_args(root, runtime, lock, lock_sha, pins, key, output))
            self.assertEqual(result.returncode, 2)
            self.assertEqual(output.read_text(encoding="utf-8"), "keep")

    def test_refuses_studio_required_helper_or_executable_marker_missing(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            runtime, lock_path, _, pins, key = self.make_inputs(root)
            lock = json.loads(lock_path.read_text(encoding="utf-8"))
            lock["files"] = [row for row in lock["files"] if row["path"] != "usr/bin/cw-cgroup-dir"]
            lock["fileCount"] = len(lock["files"])
            lock["totalBytes"] = sum(row["bytes"] for row in lock["files"])
            lock_path.write_text(json.dumps(lock, separators=(",", ":")), encoding="utf-8")
            output = root / "missing-helper.json"
            args = self.required_args(root, runtime, lock_path, sha(lock_path.read_bytes()), pins, key, output)
            self.assertEqual(self.command(root, args).returncode, 2)
            row = next(row for row in lock["files"] if row["path"] == "usr/bin/dash")
            row["executable"] = False
            lock_path.write_text(json.dumps(lock, separators=(",", ":")), encoding="utf-8")
            output = root / "non-executable.json"
            args = self.required_args(root, runtime, lock_path, sha(lock_path.read_bytes()), pins, key, output)
            result = self.command(root, args)
            self.assertEqual(result.returncode, 2, result.stderr)
            self.assertFalse(output.exists())


if __name__ == "__main__":
    unittest.main()
