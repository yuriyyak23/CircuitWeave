import hashlib
import importlib.util
import json
import os
from pathlib import Path
import stat
import subprocess
import sys
import tempfile
import unittest
from unittest import mock


SCRIPT = Path(__file__).resolve().parents[2] / "tools/linux/generate-csharp-hls-generator-route-profile.py"
INSTALLER = Path(__file__).resolve().parents[2] / "tools/linux/install-csharp-hls-generator-route-runtime.py"
PROFILE_SPEC = importlib.util.spec_from_file_location("route_profile_generator", SCRIPT)
profile_generator = importlib.util.module_from_spec(PROFILE_SPEC)
PROFILE_SPEC.loader.exec_module(profile_generator)


def sha(data):
    return hashlib.sha256(data).hexdigest()


def _append_component_entry(hasher, name, data):
    encoded_name = name.encode("utf-8")
    hasher.update(len(encoded_name).to_bytes(8, "little", signed=True))
    hasher.update(encoded_name)
    hasher.update(len(data).to_bytes(8, "little", signed=True))
    hasher.update(data)
    hasher.update(hashlib.sha256(data).digest())


def _append_component_tree(hasher, root):
    root = Path(root)
    root_mode = stat.S_IMODE(os.lstat(root).st_mode)
    if root_mode & 0o022:
        raise AssertionError(f"test component root is writable by group/other: {root}")
    entries = []
    for current, dirs, files in os.walk(root, followlinks=False):
        current_path = Path(current)
        for name in list(dirs):
            path = current_path / name
            if path.is_symlink():
                dirs.remove(name)
                entries.append(path)
            else:
                entries.append(path)
        entries.extend(current_path / name for name in files)
    entries.sort(key=lambda path: path.relative_to(root).as_posix())
    if not entries or len(entries) > 20000:
        raise AssertionError("test component tree outside host-pin bounds")
    for path in entries:
        relative = path.relative_to(root).as_posix()
        mode = stat.S_IMODE(os.lstat(path).st_mode)
        if not path.is_symlink() and mode & 0o022:
            raise AssertionError(f"test component entry is writable by group/other: {path}")
        mode_text = format(mode, "x")
        if path.is_symlink():
            _append_component_entry(hasher, "link/" + relative + "/mode=" + mode_text,
                                    os.readlink(path).encode("utf-8"))
        elif path.is_dir():
            _append_component_entry(hasher, "dir/" + relative + "/mode=" + mode_text, b"")
        else:
            _append_component_entry(hasher, "file/" + relative + "/mode=" + mode_text, path.read_bytes())


def compute_route_host_pins(runtime):
    runtime = Path(runtime)
    roslyn_hash = hashlib.sha256()
    for name in sorted(("Microsoft.CodeAnalysis.CSharp.dll", "Microsoft.CodeAnalysis.dll")):
        _append_component_entry(roslyn_hash, name, (runtime / "core" / name).read_bytes())

    runtime_hash = hashlib.sha256()
    _append_component_tree(runtime_hash, runtime / "capture/dotnet")

    driver_hash = hashlib.sha256()
    _append_component_tree(driver_hash, runtime / "core")
    _append_component_entry(driver_hash, "bwrap/bwrap", (runtime / "usr/bin/bwrap").read_bytes())
    _append_component_tree(driver_hash, runtime / "usr/lib/x86_64-linux-gnu")
    for name in ("unshare", "sleep", "chmod", "cw-cgroup-dir", "dash", "rmdir"):
        _append_component_entry(driver_hash, "host-helper/" + name,
                                (runtime / "usr/bin" / name).read_bytes())
    _append_component_entry(driver_hash, "host-helper/ld-linux-x86-64.so.2",
                            (runtime / "usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2").read_bytes())

    return {"schemaVersion": "circuitweave.csharp-hls-generator-host-pins/v1",
            "roslyn": {"id": "roslyn", "sha256": roslyn_hash.hexdigest()},
            "runtime": {"id": "runtime", "sha256": runtime_hash.hexdigest()},
            "driver": {"id": "driver", "sha256": driver_hash.hexdigest()},
            "limits": {"maxCpuQuotaMicros": 2_000_000, "maxCpuPeriodMicros": 1_000_000,
                       "maxMemoryBytes": 512 * 1024 * 1024, "maxProcesses": 64,
                       "maxWallTimeMilliseconds": 30_000, "maxGeneratedSourceCount": 128,
                       "maxGeneratedSourceBytes": 10 * 1024 * 1024, "maxOutputBytes": 2 * 1024 * 1024}}


def write_host_pins(runtime, path):
    pins = compute_route_host_pins(runtime)
    path.write_text(json.dumps(pins, separators=(",", ":")), encoding="utf-8")
    return pins


@unittest.skipUnless(os.name == "posix",
                     "host pins bind POSIX modes; run the route-profile suite in WSL/Linux")
class GeneratorRouteProfileTests(unittest.TestCase):
    def make_inputs(self, root, v2=False, v3=False, v4=False, system_release="24.04"):
        runtime = root / "runtime"
        paths = ["core/CircuitWeave.Cli", "core/CircuitWeave.Cli.dll", "core/tools/linux/run-csharp-hls-generator-route.py",
                 "core/tools/linux/run-csharp-hls-generator-observe.py", "capture/dotnet/dotnet",
                 "usr/bin/python3", "usr/bin/bwrap", "usr/bin/dash", "usr/bin/cw-cgroup-dir",
                 "usr/bin/unshare", "usr/bin/sleep", "usr/bin/chmod", "usr/bin/rmdir",
                 "core/Microsoft.CodeAnalysis.CSharp.dll", "core/Microsoft.CodeAnalysis.dll",
                 "usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2", "usr/lib/python3.14/os.py"]
        rows = []
        for index, name in enumerate(paths):
            target = runtime / name
            target.parent.mkdir(parents=True, exist_ok=True)
            data = f"file-{index}".encode()
            target.write_bytes(data)
            executable = name in {"capture/dotnet/dotnet", "usr/bin/python3", "usr/bin/bwrap", "usr/bin/dash",
                                  "usr/bin/cw-cgroup-dir", "usr/bin/unshare", "usr/bin/sleep", "usr/bin/chmod",
                                  "usr/bin/rmdir", "usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2"}
            target.chmod(0o755 if executable else 0o644)
            rows.append({"path": name, "bytes": len(data), "sha256": sha(data), "executable": executable})
        system_component = {"lockSha256": "2" * 64}
        if v4:
            system_rows = [{"path": row["path"], "length": row["bytes"], "sha256": row["sha256"]}
                           for row in rows if row["path"].startswith("usr/") and
                           row["path"] != "usr/bin/python3" and
                           not row["path"].startswith("usr/lib/python3.14/")]
            system_rows.sort(key=lambda row: row["path"].encode())
            system_lock_bytes = json.dumps(system_rows, separators=(",", ":")).encode()
            manifest = {"schema": "circuitweave.csharp-hls-route-system-runtime-inputs/v1",
                        "distribution": "ubuntu", "release": system_release, "architecture": "amd64",
                        "packages": [{"name": "demo", "version": "1.0-1", "architecture": "amd64",
                                      "fileName": "demo_1.0-1_amd64.deb", "url": "https://example.invalid/demo.deb",
                                      "sha256": "f" * 64}]}
            manifest_bytes = json.dumps(manifest, separators=(",", ":")).encode()
            manifest_sha = sha(manifest_bytes)
            receipt = {"schema": "circuitweave.csharp-hls-route-system-runtime-acquisition/v1",
                       "manifestSha256": manifest_sha, "distribution": "ubuntu", "release": system_release,
                       "architecture": "amd64", "dpkgDebVersion": "dpkg-deb test", "treeSha256": "e" * 64,
                       "fileCount": 1, "totalBytes": 1, "packages": [{"name": "demo", "version": "1.0-1",
                           "architecture": "amd64", "fileName": "demo_1.0-1_amd64.deb",
                           "archiveSha256": "f" * 64, "fileCount": 1, "expandedBytes": 1}]}
            receipt_bytes = (json.dumps(receipt, separators=(",", ":")) + "\n").encode()
            provenance = {
                "provenance/system-runtime/system-lock.json": system_lock_bytes,
                "provenance/system-runtime/inputs.v1.json": manifest_bytes,
                "provenance/system-runtime/acquisition-receipt.json": receipt_bytes,
            }
            for name, data in provenance.items():
                target = runtime / name
                target.parent.mkdir(parents=True, exist_ok=True)
                target.write_bytes(data)
                rows.append({"path": name, "bytes": len(data), "sha256": sha(data), "executable": False})
            system_component = {"lockSha256": sha(system_lock_bytes),
                "lockPath": "provenance/system-runtime/system-lock.json", "manifestSha256": manifest_sha,
                "manifestPath": "provenance/system-runtime/inputs.v1.json",
                "receiptSha256": sha(receipt_bytes), "receiptPath": "provenance/system-runtime/acquisition-receipt.json",
                "treeSha256": "e" * 64, "distribution": "ubuntu", "release": system_release, "architecture": "amd64"}
        rows.sort(key=lambda row: row["path"].encode())
        lock = {"schema": "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v1",
                "runtime": "csharp-hls-generator-route-runtime", "rid": "linux-x64",
                "sourceSnapshotSha256": "a" * 64, "fileCount": len(rows),
                "totalBytes": sum(row["bytes"] for row in rows), "files": rows}
        if v2 or v3 or v4:
            core_rows = [row for row in rows if row["path"].startswith("core/")]
            inventory = "\n".join(row["path"][5:] + "\t" + str(row["bytes"]) + "\t" + row["sha256"]
                                  for row in sorted(core_rows, key=lambda row: row["path"][5:]))
            producer_image = sha(("circuitweave-csharp-hls-producer-image/v1\n" + "A" * 64 +
                                  "\n" + inventory + "\n").encode())
            python_paths = ["usr/bin/python3", "usr/lib/python3.14/os.py"]
            by_path = {row["path"]: row for row in rows}
            python_inventory = [{"path": path, "bytes": by_path[path]["bytes"], "sha256": by_path[path]["sha256"]}
                                for path in python_paths]
            lock.update({"schema": f"circuitweave.studio.csharp-hls-generator-route-runtime-lock/{'v4' if v4 else 'v3' if v3 else 'v2'}",
                         "sourceHead": "b" * 40, "producerImageSha256": producer_image,
                         "components": {
                             "core": {"lockSha256": "c" * 64, "sourceHead": "b" * 40,
                                      "sourceSnapshotSha256": "a" * 64},
                             "capture": {"lockSha256": "d" * 64, "sdkVersion": "11.0.100",
                                         "acquisitionReceiptSha256": "e" * 64, "manifestSha256": "f" * 64,
                                         "treeSha256": "1" * 64},
                             "system": system_component,
                             "python": {"closureSha256": sha(json.dumps(python_inventory, separators=(",", ":")).encode()),
                                        "filePaths": python_paths}}})
            if v3 or v4:
                lock["components"]["core"]["buildToolchain"] = {
                    "schema": "circuitweave.csharp-hls-build-toolchain/v1", "sdkVersion": "11.0.100",
                    "sdkTreeSha256": "8" * 64, "sdkFileCount": 15000, "sdkTotalBytes": 1200000000,
                    "sdkArchiveSha512Expected": "1bec9cca2ec689b1e80245b84f2b53c9441d1aa6daccf2ceb27490768bffa95954fa585bd275def31069d874d543d9ba9e6591fe9ade2dbd9f34ec5c0fd0050c",
                    "acquisitionManifestSha256Expected": "1180acf4ed473ee1356761872b0b0394ef6dc42084a457846bab79dffbc9c6ee",
                    "globalJsonSha256": "9" * 64, "publishProfile": "release-linux-x64-self-contained-v1",
                }
        lock_path = root / "lock.json"
        lock_bytes = json.dumps(lock, separators=(",", ":")).encode()
        lock_path.write_bytes(lock_bytes)
        pins, key = root / "pins.json", root / "key.pub"
        write_host_pins(runtime, pins)
        key.write_bytes(b"public-key")
        return runtime, lock_path, sha(lock_bytes), pins, key

    def command(self, root, args):
        return subprocess.run([sys.executable, str(SCRIPT), *args], capture_output=True, text=True)

    def required_args(self, root, runtime, lock, lock_sha, pins, key, output, distribution="Ubuntu-24.04"):
        return ["--runtime-dir", str(runtime), "--lock-file", str(lock), "--lock-sha256", lock_sha,
                "--host-pins", str(pins), "--trusted-public-key", str(key), "--signing-key-id", "key-1",
                "--distribution", distribution, "--cgroup-root-wsl", "/sys/fs/cgroup/circuitweave",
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
            pins_doc = json.loads(pins.read_text(encoding="utf-8"))
            self.assertEqual(pins_doc["schemaVersion"], "circuitweave.csharp-hls-generator-host-pins/v1")
            self.assertEqual({name: pins_doc[name]["sha256"] for name in ("roslyn", "runtime", "driver")},
                             {name: compute_route_host_pins(runtime)[name]["sha256"] for name in ("roslyn", "runtime", "driver")})
            self.assertEqual(profile["schema"], "circuitweave.studio.csharp-hls-generator-route-profile/v1")
            self.assertEqual(profile["runtimeLockSha256"], lock_sha)
            self.assertEqual(profile["runtimeSourceSnapshotSha256"], "a" * 64)
            self.assertEqual(profile["hostPinsSha256"], sha(pins.read_bytes()))
            self.assertEqual(profile["trustedPublicKeySha256"], sha(key.read_bytes()))

    def test_refuses_malformed_or_out_of_bounds_host_pins_without_profile(self):
        invalid_documents = [
            {},
            {"schemaVersion": "circuitweave.csharp-hls-generator-host-pins/v2"},
            {"schemaVersion": "circuitweave.csharp-hls-generator-host-pins/v1", "unexpected": True},
        ]
        for invalid in invalid_documents:
            with self.subTest(invalid=invalid), tempfile.TemporaryDirectory() as directory:
                root = Path(directory)
                runtime, lock, lock_sha, pins, key = self.make_inputs(root)
                pins.write_text(json.dumps(invalid, separators=(",", ":")), encoding="utf-8")
                output = root / "invalid-pins-profile.json"
                result = self.command(root, self.required_args(root, runtime, lock, lock_sha, pins, key, output))
                self.assertEqual(result.returncode, 2, result.stderr)
                self.assertFalse(output.exists())

        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            runtime, lock, lock_sha, pins, key = self.make_inputs(root)
            document = json.loads(pins.read_text(encoding="utf-8"))
            document["roslyn"]["unexpected"] = True
            pins.write_text(json.dumps(document, separators=(",", ":")), encoding="utf-8")
            output = root / "nested-extra-pins-profile.json"
            result = self.command(root, self.required_args(root, runtime, lock, lock_sha, pins, key, output))
            self.assertEqual(result.returncode, 2, result.stderr)
            self.assertFalse(output.exists())

        bad_limits = [
            {"maxCpuQuotaMicros": 8_000_001},
            {"maxCpuQuotaMicros": 8_000_000, "maxCpuPeriodMicros": 999_999},
            {"maxMemoryBytes": 8 * 1024 * 1024 * 1024 + 1},
        ]
        for changed_limits in bad_limits:
            with self.subTest(changed_limits=changed_limits), tempfile.TemporaryDirectory() as directory:
                root = Path(directory)
                runtime, lock, lock_sha, pins, key = self.make_inputs(root)
                document = json.loads(pins.read_text(encoding="utf-8"))
                document["limits"].update(changed_limits)
                pins.write_text(json.dumps(document, separators=(",", ":")), encoding="utf-8")
                output = root / "invalid-limits-profile.json"
                result = self.command(root, self.required_args(root, runtime, lock, lock_sha, pins, key, output))
                self.assertEqual(result.returncode, 2, result.stderr)
                self.assertFalse(output.exists())

    def test_refuses_duplicate_or_noncanonical_host_pins_json(self):
        raw_documents = [
            '{"schemaVersion":"circuitweave.csharp-hls-generator-host-pins/v1",'
            '"schemaVersion":"circuitweave.csharp-hls-generator-host-pins/v1"}',
        ]
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            runtime, lock, lock_sha, pins, key = self.make_inputs(root)
            raw_documents.append(pins.read_text(encoding="utf-8") + "\n")
            for index, raw in enumerate(raw_documents):
                pins.write_text(raw, encoding="utf-8")
                output = root / f"noncanonical-pins-{index}.json"
                result = self.command(root, self.required_args(root, runtime, lock, lock_sha, pins, key, output))
                self.assertEqual(result.returncode, 2, result.stderr)
                self.assertFalse(output.exists())

    def test_refuses_stale_component_ids_and_hashes_without_profile(self):
        for component in ("roslyn", "runtime", "driver"):
            with self.subTest(component=component), tempfile.TemporaryDirectory() as directory:
                root = Path(directory)
                runtime, lock, lock_sha, pins, key = self.make_inputs(root)
                document = json.loads(pins.read_text(encoding="utf-8"))
                original = document[component]["sha256"]
                document[component]["sha256"] = ("0" if original[0] != "0" else "1") + original[1:]
                pins.write_text(json.dumps(document, separators=(",", ":")), encoding="utf-8")
                output = root / f"stale-{component}-profile.json"
                result = self.command(root, self.required_args(root, runtime, lock, lock_sha, pins, key, output))
                self.assertEqual(result.returncode, 2, result.stderr)
                self.assertFalse(output.exists())

        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            runtime, lock, lock_sha, pins, key = self.make_inputs(root)
            document = json.loads(pins.read_text(encoding="utf-8"))
            document["driver"]["id"] = "other-driver"
            pins.write_text(json.dumps(document, separators=(",", ":")), encoding="utf-8")
            output = root / "wrong-pin-id-profile.json"
            result = self.command(root, self.required_args(root, runtime, lock, lock_sha, pins, key, output))
            self.assertEqual(result.returncode, 2, result.stderr)
            self.assertFalse(output.exists())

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

    def test_v3_profile_accepts_toolchain_lock_and_preserves_exact_lock_pin(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            runtime, lock, lock_sha, pins, key = self.make_inputs(root, v3=True)
            output = root / "v3-profile.json"
            result = self.command(root, self.required_args(root, runtime, lock, lock_sha, pins, key, output))
            self.assertEqual(result.returncode, 0, result.stderr)
            profile = json.loads(output.read_text(encoding="utf-8"))
            self.assertEqual(profile["schema"], "circuitweave.studio.csharp-hls-generator-route-profile/v2")
            self.assertEqual(profile["runtimeLockSha256"], lock_sha)
            self.assertEqual(profile["runtimeSourceSnapshotSha256"], "a" * 64)

    def test_v4_installs_system_provenance_and_generates_pinned_profile(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            runtime, lock, lock_sha, pins, key = self.make_inputs(root, v4=True)
            installed = root / "installed-v4"
            install = subprocess.run([sys.executable, str(INSTALLER), "--runtime-dir", str(runtime),
                "--lock-file", str(lock), "--lock-sha256", lock_sha, "--install-dir", str(installed)],
                capture_output=True, text=True)
            self.assertEqual(install.returncode, 0, install.stderr)
            installed_runtime = installed / "runtime"
            installed_lock = installed / "csharp-hls-generator-route-runtime-lock.json"
            lock_doc = json.loads(installed_lock.read_text(encoding="utf-8"))
            system = lock_doc["components"]["system"]
            self.assertEqual((installed_runtime / system["lockPath"]).is_file(), True)
            output = root / "v4-profile.json"
            args = self.required_args(root, installed_runtime, installed_lock,
                lock_sha, pins, key, output)
            result = self.command(root, args)
            self.assertEqual(result.returncode, 0, result.stderr)
            profile = json.loads(output.read_text(encoding="utf-8"))
            self.assertEqual(profile["schema"], "circuitweave.studio.csharp-hls-generator-route-profile/v2")
            self.assertEqual(profile["runtimeLockSha256"], lock_sha)
            self.assertEqual(profile["sourceHead"], "b" * 40)
            self.assertEqual(profile["producerImageSha256"], lock_doc["producerImageSha256"])

    def test_ubuntu_2604_profile_matches_v4_system_identity(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            runtime, lock, lock_sha, pins, key = self.make_inputs(root, v4=True, system_release="26.04")
            output = root / "ubuntu-2604-profile.json"
            args = self.required_args(root, runtime, lock, lock_sha, pins, key, output,
                                     distribution="Ubuntu-26.04")
            result = self.command(root, args)
            self.assertEqual(result.returncode, 0, result.stderr)
            profile = json.loads(output.read_text(encoding="utf-8"))
            self.assertEqual(profile["distribution"], "Ubuntu-26.04")
            self.assertEqual(profile["schema"], "circuitweave.studio.csharp-hls-generator-route-profile/v2")

    def test_generic_ubuntu_wsl_name_matches_pinned_v4_release(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            runtime, lock, lock_sha, pins, key = self.make_inputs(root, v4=True, system_release="26.04")
            output = root / "ubuntu-profile.json"
            args = self.required_args(root, runtime, lock, lock_sha, pins, key, output,
                                     distribution="Ubuntu")
            result = self.command(root, args)
            self.assertEqual(result.returncode, 0, result.stderr)
            profile = json.loads(output.read_text(encoding="utf-8"))
            self.assertEqual(profile["distribution"], "Ubuntu")
            self.assertEqual(profile["schema"], "circuitweave.studio.csharp-hls-generator-route-profile/v2")

    def test_v5_profile_accepts_authenticated_system_identity_and_preserves_lock_pin(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            runtime, lock_path, _, pins, key = self.make_inputs(root, v4=True, system_release="26.04")
            lock = json.loads(lock_path.read_text(encoding="utf-8"))
            system = lock["components"]["system"]
            system.update({"sourceEvidenceSha256": "c" * 64,
                "sourceEvidencePath": "provenance/system-runtime/source-evidence.tar.gz",
                "sourceSnapshotSha256": "d" * 64,
                "repositorySignerFingerprint": "F6ECB3762474EDA9D21B7022871920D1991BC93C"})
            lock["schema"] = "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v5"
            lock_bytes = json.dumps(lock, separators=(",", ":")).encode()
            lock_path.write_bytes(lock_bytes)
            lock_sha = sha(lock_bytes)
            output = root / "v5-profile.json"
            args = self.required_args(root, runtime, lock_path, lock_sha, pins, key, output,
                                      distribution="Ubuntu-26.04")
            rows = lock["files"]
            with mock.patch.object(profile_generator._INSTALLER, "verify",
                    return_value=(lock_bytes, rows, lock)), mock.patch.object(sys, "argv", [str(SCRIPT), *args]):
                self.assertEqual(0, profile_generator.main())
            profile = json.loads(output.read_text(encoding="utf-8"))
            self.assertEqual("circuitweave.studio.csharp-hls-generator-route-profile/v2", profile["schema"])
            self.assertEqual(lock_sha, profile["runtimeLockSha256"])
            self.assertEqual("Ubuntu-26.04", profile["distribution"])

    def test_v6_profile_preserves_package_file_inventory_lock_pin(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            runtime, lock_path, _, pins, key = self.make_inputs(root, v4=True, system_release="26.04")
            lock = json.loads(lock_path.read_text(encoding="utf-8"))
            system = lock["components"]["system"]
            system.update({"sourceEvidenceSha256": "c" * 64,
                "sourceEvidencePath": "provenance/system-runtime/source-evidence.tar.gz",
                "sourceSnapshotSha256": "d" * 64,
                "repositorySignerFingerprint": "F6ECB3762474EDA9D21B7022871920D1991BC93C",
                "packageFileInventoryPath": "provenance/system-runtime/package-file-inventory.v1.json",
                "packageFileInventorySha256": "e" * 64})
            lock["schema"] = profile_generator.LOCK_SCHEMA_V6
            lock_bytes = json.dumps(lock, separators=(",", ":")).encode()
            lock_path.write_bytes(lock_bytes)
            lock_sha = sha(lock_bytes)
            output = root / "v6-profile.json"
            args = self.required_args(root, runtime, lock_path, lock_sha, pins, key, output,
                                      distribution="Ubuntu-26.04")
            rows = lock["files"]
            with mock.patch.object(profile_generator._INSTALLER, "verify",
                    return_value=(lock_bytes, rows, lock)), mock.patch.object(sys, "argv", [str(SCRIPT), *args]):
                self.assertEqual(0, profile_generator.main())
            profile = json.loads(output.read_text(encoding="utf-8"))
            self.assertEqual("circuitweave.studio.csharp-hls-generator-route-profile/v2", profile["schema"])
            self.assertEqual(lock_sha, profile["runtimeLockSha256"])
            self.assertEqual("Ubuntu-26.04", profile["distribution"])

    def test_refuses_malformed_or_mismatched_distribution(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            runtime, lock, lock_sha, pins, key = self.make_inputs(root, v4=True, system_release="26.04")
            output = root / "bad-distribution.json"
            malformed = self.required_args(root, runtime, lock, lock_sha, pins, key, output,
                                           distribution="Ubuntu-26-04")
            self.assertNotEqual(self.command(root, malformed).returncode, 0)
            self.assertFalse(output.exists())
            mismatched = self.required_args(root, runtime, lock, lock_sha, pins, key, output,
                                            distribution="Ubuntu-24.04")
            self.assertEqual(self.command(root, mismatched).returncode, 2)
            self.assertFalse(output.exists())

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
