import hashlib
import importlib.util
import base64
import copy
import ctypes
import errno
import json
import os
from pathlib import Path
import shutil
import subprocess
import stat
import sys
import tempfile
import unittest
from unittest import mock
from jsonschema import Draft202012Validator


SCRIPT = Path(__file__).resolve().parents[2] / "tools/linux/install-csharp-hls-generator-route-runtime.py"
REAL_SOURCE_EVIDENCE = Path("/home/yuriy/cw-hls-handoff-20261130/system-runtime-source-evidence-resolute-r2.tar.gz")
REAL_SOURCE_MANIFEST = Path(__file__).resolve().parents[2] / "tools/linux/pins/csharp-hls-route-system-runtime-inputs.ubuntu-26.04.v1.json"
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

    def test_v2_lock_rechecks_component_pins_python_closure_and_producer_image(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            runtime = root / "runtime"
            payloads = {"core/CircuitWeave.Cli": b"apphost", "core/CircuitWeave.Cli.dll": b"managed",
                        "usr/bin/python3": b"python"}
            files = []
            for relative, data in payloads.items():
                path = runtime / relative
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(data)
                files.append({"path": relative, "bytes": len(data), "sha256": sha(data),
                              "executable": relative == "usr/bin/python3"})
            files.sort(key=lambda row: row["path"])
            core_rows = [row for row in files if row["path"].startswith("core/")]
            inventory = "\n".join(row["path"][5:] + "\t" + str(row["bytes"]) + "\t" + row["sha256"]
                                  for row in sorted(core_rows, key=lambda row: row["path"][5:]))
            source_snapshot = "a" * 64
            producer_image = sha(("circuitweave-csharp-hls-producer-image/v1\n" + source_snapshot.upper() +
                                  "\n" + inventory + "\n").encode())
            lock = {"schema": installer.SCHEMA_V2, "runtime": "csharp-hls-generator-route-runtime",
                    "rid": "linux-x64", "sourceHead": "b" * 40,
                    "sourceSnapshotSha256": source_snapshot, "producerImageSha256": producer_image,
                    "components": {
                        "core": {"lockSha256": "c" * 64, "sourceHead": "b" * 40,
                                 "sourceSnapshotSha256": source_snapshot},
                        "capture": {"lockSha256": "d" * 64, "sdkVersion": "11.0.100",
                                    "acquisitionReceiptSha256": "e" * 64, "manifestSha256": "f" * 64,
                                    "treeSha256": "1" * 64},
                        "system": {"lockSha256": "2" * 64},
                        "python": {"closureSha256": sha(json.dumps([
                            {"path": "usr/bin/python3", "bytes": len(payloads["usr/bin/python3"]),
                             "sha256": sha(payloads["usr/bin/python3"])}], separators=(",", ":")).encode()),
                                   "filePaths": ["usr/bin/python3"]}},
                    "fileCount": len(files), "totalBytes": sum(row["bytes"] for row in files), "files": files}
            lock_path = root / "lock.json"
            lock_path.write_text(json.dumps(lock, separators=(",", ":")), encoding="utf-8")
            lock_sha = sha(lock_path.read_bytes())
            _, _, verified = installer.verify(runtime, lock_path, lock_sha)
            self.assertEqual(verified["producerImageSha256"], producer_image)
            lock["producerImageSha256"] = "0" * 64
            lock_path.write_text(json.dumps(lock, separators=(",", ":")), encoding="utf-8")
            with self.assertRaisesRegex(ValueError, "producer image identity"):
                installer.verify(runtime, lock_path, sha(lock_path.read_bytes()))

            build_toolchain = {
                "schema": "circuitweave.csharp-hls-build-toolchain/v1", "sdkVersion": "11.0.100",
                "sdkTreeSha256": "8" * 64, "sdkFileCount": 15000, "sdkTotalBytes": 1200000000,
                "sdkArchiveSha512Expected": "1bec9cca2ec689b1e80245b84f2b53c9441d1aa6daccf2ceb27490768bffa95954fa585bd275def31069d874d543d9ba9e6591fe9ade2dbd9f34ec5c0fd0050c",
                "acquisitionManifestSha256Expected": "1180acf4ed473ee1356761872b0b0394ef6dc42084a457846bab79dffbc9c6ee",
                "globalJsonSha256": "9" * 64, "publishProfile": "release-linux-x64-self-contained-v1",
            }
            lock["schema"] = installer.SCHEMA_V3
            lock["producerImageSha256"] = producer_image
            lock["components"]["core"]["buildToolchain"] = build_toolchain
            lock_path.write_text(json.dumps(lock, separators=(",", ":")), encoding="utf-8")
            _, _, verified = installer.verify(runtime, lock_path, sha(lock_path.read_bytes()))
            self.assertEqual(verified["components"]["core"]["buildToolchain"], build_toolchain)
            lock["components"]["core"]["buildToolchain"]["sdkArchiveSha512Expected"] = "0" * 128
            lock_path.write_text(json.dumps(lock, separators=(",", ":")), encoding="utf-8")
            with self.assertRaisesRegex(ValueError, "build-toolchain metadata"):
                installer.verify(runtime, lock_path, sha(lock_path.read_bytes()))

    def test_v4_verifies_system_provenance_artifacts_and_cross_links(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            runtime = root / "runtime"
            acquired_payload = b"sys"
            system_rows = [{"path": "usr/bin/demo", "length": len(acquired_payload),
                            "sha256": sha(acquired_payload).upper()}]
            system_lock_bytes = json.dumps(system_rows, separators=(",", ":")).encode()
            manifest = {"schema": "circuitweave.csharp-hls-route-system-runtime-inputs/v1",
                        "distribution": "ubuntu", "release": "24.04", "architecture": "amd64",
                        "packages": [{"name": "demo", "version": "1.0-1", "architecture": "amd64",
                                      "fileName": "demo_1.0-1_amd64.deb", "url": "https://example.invalid/demo.deb",
                                      "sha256": "f" * 64}]}
            manifest_bytes = json.dumps(manifest, separators=(",", ":")).encode()
            manifest_sha = sha(manifest_bytes)
            receipt = {"schema": "circuitweave.csharp-hls-route-system-runtime-acquisition/v1",
                       "manifestSha256": manifest_sha, "distribution": "ubuntu", "release": "24.04",
                       "architecture": "amd64", "dpkgDebVersion": "dpkg-deb test", "treeSha256": "e" * 64,
                       "fileCount": 1, "totalBytes": len(acquired_payload), "packages": [{
                           "name": "demo", "version": "1.0-1", "architecture": "amd64",
                           "fileName": "demo_1.0-1_amd64.deb", "archiveSha256": "f" * 64,
                           "fileCount": 1, "expandedBytes": len(acquired_payload)}]}
            receipt_bytes = (json.dumps(receipt, separators=(",", ":")) + "\n").encode()
            payloads = {"core/CircuitWeave.Cli": b"apphost", "core/CircuitWeave.Cli.dll": b"managed",
                        "usr/bin/python3": b"python", "usr/bin/demo": acquired_payload,
                        installer.SYSTEM_LOCK_PATH: system_lock_bytes,
                        installer.SYSTEM_MANIFEST_PATH: manifest_bytes,
                        installer.SYSTEM_RECEIPT_PATH: receipt_bytes}
            rows = []
            for relative, data in payloads.items():
                path = runtime / relative
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(data)
                rows.append({"path": relative, "bytes": len(data), "sha256": sha(data),
                             "executable": relative == "usr/bin/python3"})
            rows.sort(key=lambda row: row["path"])
            core_rows = [row for row in rows if row["path"].startswith("core/")]
            inventory = "\n".join(row["path"][5:] + "\t" + str(row["bytes"]) + "\t" + row["sha256"]
                                  for row in core_rows)
            source_snapshot = "a" * 64
            producer_image = sha(("circuitweave-csharp-hls-producer-image/v1\n" + source_snapshot.upper() +
                                  "\n" + inventory + "\n").encode())
            python_inventory = [{"path": "usr/bin/python3", "bytes": len(payloads["usr/bin/python3"]),
                                 "sha256": sha(payloads["usr/bin/python3"])}]
            system_component = {"lockSha256": sha(system_lock_bytes), "lockPath": installer.SYSTEM_LOCK_PATH,
                "manifestSha256": manifest_sha, "manifestPath": installer.SYSTEM_MANIFEST_PATH,
                "receiptSha256": sha(receipt_bytes), "receiptPath": installer.SYSTEM_RECEIPT_PATH,
                "treeSha256": "e" * 64, "distribution": "ubuntu", "release": "24.04", "architecture": "amd64"}
            toolchain = {"schema": "circuitweave.csharp-hls-build-toolchain/v1", "sdkVersion": "11.0.100",
                "sdkTreeSha256": "8" * 64, "sdkFileCount": 15000, "sdkTotalBytes": 1200000000,
                "sdkArchiveSha512Expected": "1bec9cca2ec689b1e80245b84f2b53c9441d1aa6daccf2ceb27490768bffa95954fa585bd275def31069d874d543d9ba9e6591fe9ade2dbd9f34ec5c0fd0050c",
                "acquisitionManifestSha256Expected": "1180acf4ed473ee1356761872b0b0394ef6dc42084a457846bab79dffbc9c6ee",
                "globalJsonSha256": "9" * 64, "publishProfile": "release-linux-x64-self-contained-v1"}
            lock = {"schema": installer.SCHEMA_V4, "runtime": "csharp-hls-generator-route-runtime",
                    "rid": "linux-x64", "sourceHead": "b" * 40, "sourceSnapshotSha256": source_snapshot,
                    "producerImageSha256": producer_image, "components": {
                        "core": {"lockSha256": "c" * 64, "sourceHead": "b" * 40,
                                 "sourceSnapshotSha256": source_snapshot, "buildToolchain": toolchain},
                        "capture": {"lockSha256": "d" * 64, "sdkVersion": "11.0.100",
                                    "acquisitionReceiptSha256": "1" * 64, "manifestSha256": "2" * 64,
                                    "treeSha256": "3" * 64},
                        "system": system_component,
                        "python": {"closureSha256": sha(json.dumps(python_inventory, separators=(",", ":")).encode()),
                                   "filePaths": ["usr/bin/python3"]}},
                    "fileCount": len(rows), "totalBytes": sum(row["bytes"] for row in rows), "files": rows}
            lock_path = root / "lock.json"
            lock_path.write_text(json.dumps(lock, separators=(",", ":")), encoding="utf-8")
            lock_sha = sha(lock_path.read_bytes())
            _, _, verified = installer.verify(runtime, lock_path, lock_sha)
            self.assertEqual(verified["components"]["system"], system_component)

            lock["components"]["system"]["manifestSha256"] = "0" * 64
            lock_path.write_text(json.dumps(lock, separators=(",", ":")), encoding="utf-8")
            with self.assertRaisesRegex(ValueError, "provenance file is not bound"):
                installer.verify(runtime, lock_path, sha(lock_path.read_bytes()))

    @unittest.skipUnless(sys.platform == "linux" and REAL_SOURCE_EVIDENCE.is_file(),
                         "real Ubuntu 26.04 source evidence is only available inside WSL")
    def test_v7_reverifies_signed_source_evidence_and_encoded_posix_paths(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            runtime = root / "runtime"
            runtime.mkdir()
            manifest_bytes = REAL_SOURCE_MANIFEST.read_bytes()
            manifest = json.loads(manifest_bytes)
            evidence_bytes = REAL_SOURCE_EVIDENCE.read_bytes()
            evidence_sha = sha(evidence_bytes)
            snapshot_sha = "fb323acf596b0ba8197bf4c9d355be5b0b63aee7fc8728045e86c773358af41c"
            archive_fingerprint = "F6ECB3762474EDA9D21B7022871920D1991BC93C"

            acquired = b"sys"
            package_row = {"path": "usr/bin/demo", "bytes": len(acquired),
                           "sha256": sha(acquired), "executable": False}
            python_bytes = b"python"
            python_row = {"path": "usr/bin/python3", "bytes": len(python_bytes),
                          "sha256": sha(python_bytes), "executable": True}
            stdlib_bytes = b"module"
            stdlib_row = {"path": "usr/lib/python3.14/encodings/rot_13.py", "bytes": len(stdlib_bytes),
                          "sha256": sha(stdlib_bytes), "executable": True}
            package_files = sorted([package_row, python_row, stdlib_row],
                                   key=lambda row: row["path"].encode("utf-8"))
            special_paths = [r"usr/lib/systemd/system/system-systemd\x2dmute\x2dconsole.slice",
                             "usr/lib/systemd/system/systemd-ask-password@.service",
                             "usr/lib/cargo/bin/coreutils/[", "usr/share/doc/demo/Å.txt"]
            special_payloads = {path: ("unit:" + str(index)).encode()
                                for index, path in enumerate(special_paths)}
            package_files.extend({"path": path, "bytes": len(payload), "sha256": sha(payload),
                                  "executable": False}
                                 for path, payload in special_payloads.items())
            package_files.sort(key=lambda row: row["path"].encode("utf-8"))
            tree_sha = sha(json.dumps(package_files, ensure_ascii=False, separators=(",", ":")).encode())
            system_lock = [{"path": installer._PUBLISHER.encode_portable_posix_path("usr/bin/demo"),
                            "length": len(acquired), "sha256": sha(acquired)}]
            system_lock.extend({"path": installer._PUBLISHER.encode_portable_posix_path(path),
                                "length": len(payload), "sha256": sha(payload)}
                               for path, payload in special_payloads.items())
            system_lock.sort(key=lambda row: row["path"].encode("utf-8"))
            system_lock_bytes = json.dumps(system_lock, separators=(",", ":")).encode()
            package_inventory = {"schema": installer.SYSTEM_PACKAGE_FILE_INVENTORY_SCHEMA,
                "distribution": "ubuntu", "release": "26.04", "architecture": "amd64", "files": package_files}
            package_inventory_bytes = json.dumps(package_inventory, ensure_ascii=False,
                separators=(",", ":")).encode()
            package_inventory_sha = sha(package_inventory_bytes)
            package_rows = []
            for index, item in enumerate(manifest["packages"]):
                package_rows.append({"name": item["name"], "version": item["version"],
                    "architecture": item["architecture"], "fileName": item["fileName"],
                    "archiveSha256": item["sha256"], "fileCount": len(package_files) if index == 0 else 0,
                    "expandedBytes": sum(row["bytes"] for row in package_files) if index == 0 else 0})
            receipt = {"schema": installer.SYSTEM_ACQUISITION_V9,
                "manifestSha256": sha(manifest_bytes), "distribution": "ubuntu", "release": "26.04",
                "architecture": "amd64", "dpkgDebVersion": "dpkg-deb test", "treeSha256": tree_sha,
                "fileCount": len(package_files), "totalBytes": sum(row["bytes"] for row in package_files),
                "packages": package_rows,
                "omittedSymlinkCount": 0, "omittedSymlinks": [],
                "sourceEvidenceSha256": evidence_sha, "sourceSnapshotSha256": snapshot_sha,
                "repositorySignerFingerprint": archive_fingerprint}
            receipt_bytes = (json.dumps(receipt, separators=(",", ":")) + "\n").encode()
            payloads = {"core/CircuitWeave.Cli": b"apphost", "core/CircuitWeave.Cli.dll": b"managed",
                "usr/bin/python3": python_bytes, "usr/lib/python3.14/encodings/rot_13.py": stdlib_bytes,
                "capture/dotnet/dotnet": b"capture-dotnet",
                "capture/dotnet/sdk/11.0.100/MSBuild.dll": b"capture-msbuild",
                "usr/bin/demo": acquired,
                installer.SYSTEM_LOCK_PATH: system_lock_bytes,
                installer.SYSTEM_MANIFEST_PATH: manifest_bytes,
                installer.SYSTEM_RECEIPT_PATH: receipt_bytes,
                installer.SYSTEM_SOURCE_EVIDENCE_PATH: evidence_bytes,
                installer.SYSTEM_PACKAGE_FILE_INVENTORY_PATH: package_inventory_bytes}
            payloads.update(special_payloads)
            rows = []
            for relative, payload in payloads.items():
                path = runtime / relative
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(payload)
                lock_relative = (installer._PUBLISHER.encode_portable_posix_path(relative)
                                 if relative in special_payloads else relative)
                rows.append({"path": lock_relative, "bytes": len(payload), "sha256": sha(payload),
                             "executable": relative in ("usr/bin/python3", "capture/dotnet/dotnet")})
            rows.sort(key=lambda row: row["path"].encode("utf-8"))
            core_rows = [row for row in rows if row["path"].startswith("core/")]
            inventory = "\n".join(row["path"][5:] + "\t" + str(row["bytes"]) + "\t" + row["sha256"]
                                  for row in core_rows)
            source_snapshot = "a" * 64
            producer_image = sha(("circuitweave-csharp-hls-producer-image/v1\n" + source_snapshot.upper() +
                                  "\n" + inventory + "\n").encode())
            python_inventory = [{"path": path, "bytes": len(payloads[path]), "sha256": sha(payloads[path])}
                                for path in ("usr/bin/python3", "usr/lib/python3.14/encodings/rot_13.py")]
            toolchain = {"schema": "circuitweave.csharp-hls-build-toolchain/v1", "sdkVersion": "11.0.100",
                "sdkTreeSha256": "8" * 64, "sdkFileCount": 15000, "sdkTotalBytes": 1200000000,
                "sdkArchiveSha512Expected": "1bec9cca2ec689b1e80245b84f2b53c9441d1aa6daccf2ceb27490768bffa95954fa585bd275def31069d874d543d9ba9e6591fe9ade2dbd9f34ec5c0fd0050c",
                "acquisitionManifestSha256Expected": "1180acf4ed473ee1356761872b0b0394ef6dc42084a457846bab79dffbc9c6ee",
                "globalJsonSha256": "9" * 64, "publishProfile": "release-linux-x64-self-contained-v1"}
            system = {"lockSha256": sha(system_lock_bytes), "lockPath": installer.SYSTEM_LOCK_PATH,
                "manifestSha256": sha(manifest_bytes), "manifestPath": installer.SYSTEM_MANIFEST_PATH,
                "receiptSha256": sha(receipt_bytes), "receiptPath": installer.SYSTEM_RECEIPT_PATH,
                "treeSha256": tree_sha, "distribution": "ubuntu", "release": "26.04", "architecture": "amd64",
                "sourceEvidenceSha256": evidence_sha, "sourceEvidencePath": installer.SYSTEM_SOURCE_EVIDENCE_PATH,
                "sourceSnapshotSha256": snapshot_sha, "repositorySignerFingerprint": archive_fingerprint,
                "packageFileInventoryPath": installer.SYSTEM_PACKAGE_FILE_INVENTORY_PATH,
                "packageFileInventorySha256": package_inventory_sha}
            lock = {"schema": installer.SCHEMA_V7, "runtime": "csharp-hls-generator-route-runtime",
                "rid": "linux-x64", "sourceHead": "b" * 40, "sourceSnapshotSha256": source_snapshot,
                "pathEncoding": installer.PATH_ENCODING_V1,
                "producerImageSha256": producer_image, "components": {
                    "core": {"lockSha256": "c" * 64, "sourceHead": "b" * 40,
                             "sourceSnapshotSha256": source_snapshot, "buildToolchain": toolchain},
                    "capture": {"lockSha256": "d" * 64, "sdkVersion": "11.0.100",
                                "acquisitionReceiptSha256": "1" * 64, "manifestSha256": "2" * 64,
                                "treeSha256": "3" * 64},
                    "system": system,
                    "python": {"closureSha256": sha(json.dumps(python_inventory, separators=(",", ":")).encode()),
                               "filePaths": ["usr/bin/python3", "usr/lib/python3.14/encodings/rot_13.py"]}},
                "fileCount": len(rows), "totalBytes": sum(row["bytes"] for row in rows), "files": rows}
            lock_path = root / "lock.json"
            lock_path.write_text(json.dumps(lock, separators=(",", ":")), encoding="utf-8")
            _, _, verified = installer.verify(runtime, lock_path, sha(lock_path.read_bytes()))
            self.assertEqual(snapshot_sha, verified["components"]["system"]["sourceSnapshotSha256"])

            capture_rows = sorted([{"path": path.removeprefix("capture/dotnet/"),
                "bytes": len(payloads[path]), "sha256": sha(payloads[path]),
                "executable": path == "capture/dotnet/dotnet"}
                for path in payloads if path.startswith("capture/dotnet/")],
                key=lambda row: row["path"].encode("utf-8"))
            capture_tree = sha(json.dumps(capture_rows, ensure_ascii=False, separators=(",", ":")).encode())
            capture_total = sum(row["bytes"] for row in capture_rows)
            sdk_rows = [{"path": row["path"].removeprefix("sdk/11.0.100/"), "kind": "file",
                         "bytes": row["bytes"], "sha256": row["sha256"], "executable": row["executable"]}
                        for row in capture_rows if row["path"].startswith("sdk/11.0.100/")]
            sdk_tree = sha(b"circuitweave-csharp-hls-sdk-tree/v1\n" +
                json.dumps(sdk_rows, ensure_ascii=False, separators=(",", ":")).encode())
            v8 = json.loads(json.dumps(lock))
            v8["schema"] = installer.SCHEMA_V8
            v8["components"]["capture"].update({"fileCount": len(capture_rows), "totalBytes": capture_total,
                "treeSha256": capture_tree})
            v8["pathEncoding"] = installer.PATH_ENCODING_V1
            v8_toolchain = dict(toolchain)
            v8_toolchain.update({"schema": "circuitweave.csharp-hls-build-toolchain/v2",
                "sdkTreeSha256": sdk_tree, "sdkFileCount": len(sdk_rows),
                "sdkTotalBytes": sum(row["bytes"] for row in sdk_rows),
                "captureAcquisition": {"lockSha256": v8["components"]["capture"]["lockSha256"],
                    "receiptSha256": v8["components"]["capture"]["acquisitionReceiptSha256"],
                    "manifestSha256": v8["components"]["capture"]["manifestSha256"],
                    "treeSha256": capture_tree, "fileCount": len(capture_rows), "totalBytes": capture_total}})
            v8["components"]["core"]["buildToolchain"] = v8_toolchain
            v8_path = root / "linked-v8-lock.json"
            v8_path.write_text(json.dumps(v8, separators=(",", ":")), encoding="utf-8")
            _, _, linked = installer.verify(runtime, v8_path, sha(v8_path.read_bytes()))
            self.assertEqual(installer.SCHEMA_V8, linked["schema"])
            installed_v8 = root / "installed-v8"
            install_v8 = subprocess.run([sys.executable, str(SCRIPT), "--runtime-dir", str(runtime),
                "--lock-file", str(v8_path), "--lock-sha256", sha(v8_path.read_bytes()),
                "--install-dir", str(installed_v8)], capture_output=True, text=True)
            self.assertEqual(0, install_v8.returncode, install_v8.stderr)
            self.assertEqual(v8_path.read_bytes(), (installed_v8 / installer.LOCK_NAME).read_bytes())
            v8_lock_only = json.loads(json.dumps(v8))
            v8_lock_only["components"]["system"] = {"lockSha256": "2" * 64}
            lock_only_path = root / "linked-v8-lock-only.json"
            lock_only_path.write_text(json.dumps(v8_lock_only, separators=(",", ":")), encoding="utf-8")
            _, _, lock_only_verified = installer.verify(runtime, lock_only_path,
                sha(lock_only_path.read_bytes()))
            self.assertEqual({"lockSha256": "2" * 64}, lock_only_verified["components"]["system"])

            # v9 carries the reviewed cgroup-dir helper as an independently cross-linked component.
            v8_runtime = root / "runtime-v8"
            shutil.copytree(runtime, v8_runtime)
            helper_paths = {installer.CGROUP_HELPER_SOURCE_PATH: b"int main(void) { return 0; }\n",
                installer.CGROUP_HELPER_LICENSE_PATH: b"synthetic license\n",
                installer.CGROUP_HELPER_BINARY_PATH: b"synthetic executable bytes",
                installer.CGROUP_HELPER_RECEIPT_PATH: b"", installer.CGROUP_HELPER_LOCK_PATH: b""}
            source_sha = sha(helper_paths[installer.CGROUP_HELPER_SOURCE_PATH])
            license_sha = sha(helper_paths[installer.CGROUP_HELPER_LICENSE_PATH])
            source_snapshot_rows = sorted([
                (installer.CGROUP_HELPER_SOURCE_PATH_IN_REPO, len(helper_paths[installer.CGROUP_HELPER_SOURCE_PATH]), source_sha),
                (installer.CGROUP_HELPER_LICENSE_PATH_IN_REPO, len(helper_paths[installer.CGROUP_HELPER_LICENSE_PATH]), license_sha)],
                key=lambda row: row[0].encode())
            source_snapshot_bytes = b"circuitweave.csharp-hls-route-cgroup-helper-source-snapshot/v1\n" + b"".join(
                f"{p}\t{n}\t{h}\n".encode() for p, n, h in source_snapshot_rows)
            source_snapshot_sha = sha(source_snapshot_bytes)
            toolchain = {"schema": "circuitweave.csharp-hls-route-cgroup-helper-toolchain/v1",
                "distribution": "Ubuntu 24.04", "architecture": "x86_64", "compiler": "gcc-13",
                "compilerVersion": "13.3.0", "packages": {name: "synthetic" for name in
                    ("gcc-13", "cpp-13", "binutils", "libc6-dev")}, "files": [{"path": "/usr/bin/gcc-13"}],
                "environment": {"PATH": "/usr/bin:/bin", "LC_ALL": "C", "LANG": "C"}}
            toolchain_sha = sha(installer.canonical_json_bytes(toolchain))
            receipt = {"schema": installer.CGROUP_HELPER_RECEIPT_SCHEMA, "sourceRepository": "CircuitWeave-Studio",
                "sourceCommit": "e" * 40, "sourcePath": installer.CGROUP_HELPER_SOURCE_PATH_IN_REPO,
                "sourceSha256": source_sha, "sourceSnapshotSha256": source_snapshot_sha,
                "licensePath": installer.CGROUP_HELPER_LICENSE_PATH_IN_REPO, "licenseSha256": license_sha,
                "target": {"distribution": "Ubuntu", "release": "24.04", "architecture": "x86_64"},
                "toolchain": toolchain, "toolchainIdentitySha256": toolchain_sha,
                "buildArguments": ["-static-pie", "-O2"], "buildCommand": ["/usr/bin/gcc-13", "-static-pie", "-O2", "-o",
                    "<output>/usr/bin/cw-cgroup-dir", "<source>/wsl-cgroup-dir.c"],
                "environment": {"PATH": "/usr/bin:/bin", "LC_ALL": "C", "LANG": "C"},
                "reproducibility": "two-clean-builds-byte-identical", "binaryPath": installer.CGROUP_HELPER_BINARY_PATH,
                "binaryBytes": len(helper_paths[installer.CGROUP_HELPER_BINARY_PATH]),
                "binarySha256": sha(helper_paths[installer.CGROUP_HELPER_BINARY_PATH]), "binaryBuildIdSha1": "f" * 40}
            helper_paths[installer.CGROUP_HELPER_RECEIPT_PATH] = installer.canonical_json_bytes(receipt)
            receipt_sha = sha(helper_paths[installer.CGROUP_HELPER_RECEIPT_PATH])
            helper_files = []
            for helper_path in sorted((installer.CGROUP_HELPER_SOURCE_PATH, installer.CGROUP_HELPER_LICENSE_PATH,
                    installer.CGROUP_HELPER_RECEIPT_PATH, installer.CGROUP_HELPER_BINARY_PATH), key=lambda p: p.encode()):
                payload = helper_paths[helper_path]
                helper_files.append({"path": helper_path, "bytes": len(payload), "sha256": sha(payload)})
            helper_total = sum(item["bytes"] for item in helper_files)
            helper_lock = {"schema": installer.CGROUP_HELPER_LOCK_SCHEMA, "component": "cw-cgroup-dir",
                "sourceRepository": "CircuitWeave-Studio", "sourceCommit": "e" * 40,
                "sourcePath": installer.CGROUP_HELPER_SOURCE_PATH_IN_REPO, "sourceSha256": source_sha,
                "sourceSnapshotSha256": source_snapshot_sha, "licensePath": installer.CGROUP_HELPER_LICENSE_PATH_IN_REPO,
                "licenseSha256": license_sha, "buildReceiptPath": installer.CGROUP_HELPER_RECEIPT_PATH,
                "buildReceiptSha256": receipt_sha, "toolchainIdentitySha256": toolchain_sha,
                "binaryPath": installer.CGROUP_HELPER_BINARY_PATH, "binaryBytes": receipt["binaryBytes"],
                "binarySha256": receipt["binarySha256"], "fileCount": 4, "totalBytes": helper_total,
                "files": helper_files}
            helper_paths[installer.CGROUP_HELPER_LOCK_PATH] = installer.canonical_json_bytes(helper_lock)
            component = {"lockSha256": sha(helper_paths[installer.CGROUP_HELPER_LOCK_PATH]),
                "lockPath": installer.CGROUP_HELPER_LOCK_PATH, "sourceCommit": "e" * 40,
                "sourceSnapshotSha256": source_snapshot_sha, "sourceSha256": source_sha,
                "licenseSha256": license_sha, "buildReceiptSha256": receipt_sha,
                "toolchainIdentitySha256": toolchain_sha, "binaryPath": installer.CGROUP_HELPER_BINARY_PATH,
                "binarySha256": receipt["binarySha256"], "binaryBytes": receipt["binaryBytes"],
                "fileCount": 4, "totalBytes": helper_total}
            v9 = json.loads(json.dumps(v8))
            v9["schema"] = installer.SCHEMA_V9
            v9["components"]["cgroupHelper"] = component
            encode_path = installer._PUBLISHER.encode_portable_posix_path
            for raw_path, payload in helper_paths.items():
                target = runtime.joinpath(*raw_path.split("/"))
                target.parent.mkdir(parents=True, exist_ok=True)
                target.write_bytes(payload)
                v9["files"].append({"path": encode_path(raw_path), "bytes": len(payload), "sha256": sha(payload),
                                    "executable": raw_path == installer.CGROUP_HELPER_BINARY_PATH})
            v9["files"].sort(key=lambda row: row["path"].encode())
            v9["fileCount"] = len(v9["files"])
            v9["totalBytes"] = sum(row["bytes"] for row in v9["files"])
            v9_path = root / "linked-v9-lock.json"
            v9_path.write_text(json.dumps(v9, separators=(",", ":")), encoding="utf-8")
            _, _, accepted_v9 = installer.verify(runtime, v9_path, sha(v9_path.read_bytes()))
            self.assertEqual(installer.SCHEMA_V9, accepted_v9["schema"])
            v9_schema = json.loads((Path(__file__).resolve().parents[2] /
                "schemas/csharp-hls-generator-route-runtime-lock.v9.schema.json").read_text(encoding="utf-8"))
            Draft202012Validator.check_schema(v9_schema)
            v9_validator = Draft202012Validator(v9_schema)
            self.assertEqual([], list(v9_validator.iter_errors(v9)))
            for helper_hash_field in ("lockSha256", "sourceSnapshotSha256", "sourceSha256", "licenseSha256",
                                      "buildReceiptSha256", "toolchainIdentitySha256", "binarySha256"):
                malformed_v9 = copy.deepcopy(v9)
                malformed_v9["components"]["cgroupHelper"][helper_hash_field] = 17
                self.assertTrue(list(v9_validator.iter_errors(malformed_v9)),
                    "v9 JSON Schema must reject a non-string cgroup-helper SHA field: " + helper_hash_field)
            bad_v9 = json.loads(json.dumps(v9))
            bad_v9["components"]["cgroupHelper"]["binarySha256"] = "0" * 64
            v9_path.write_text(json.dumps(bad_v9, separators=(",", ":")), encoding="utf-8")
            with self.assertRaisesRegex(ValueError, "disagrees with its component pin|disagrees with its source/build pins"):
                installer.verify(runtime, v9_path, sha(v9_path.read_bytes()))
            for name, mutate, reason in (
                    ("lock-sha", lambda doc: doc["components"]["core"]["buildToolchain"]["captureAcquisition"].update(lockSha256="0" * 64), "capture-acquisition pins disagree"),
                    ("receipt-sha", lambda doc: doc["components"]["core"]["buildToolchain"]["captureAcquisition"].update(receiptSha256="0" * 64), "capture-acquisition pins disagree"),
                    ("manifest-sha", lambda doc: doc["components"]["core"]["buildToolchain"]["captureAcquisition"].update(manifestSha256="0" * 64), "capture-acquisition pins disagree"),
                    ("tree-sha", lambda doc: (doc["components"]["core"]["buildToolchain"]["captureAcquisition"].update(treeSha256="0" * 64), doc["components"]["capture"].update(treeSha256="0" * 64)), "capture rows do not match"),
                    ("file-count", lambda doc: doc["components"]["core"]["buildToolchain"]["captureAcquisition"].update(fileCount=doc["components"]["capture"]["fileCount"] + 1), "capture-acquisition pins disagree"),
                    ("sdk-tree", lambda doc: doc["components"]["core"]["buildToolchain"].update(sdkTreeSha256="0" * 64), "Core SDK tree differs")):
                mutated = json.loads(json.dumps(v8))
                mutate(mutated)
                v8_path.write_text(json.dumps(mutated, separators=(",", ":")), encoding="utf-8")
                with self.assertRaisesRegex(ValueError, reason):
                    installer.verify(v8_runtime, v8_path, sha(v8_path.read_bytes()))
            lock_path.write_text(json.dumps(lock, separators=(",", ":")), encoding="utf-8")
            _, _, verified = installer.verify(v8_runtime, lock_path, sha(lock_path.read_bytes()))
            for raw in special_paths:
                encoded = installer._PUBLISHER.encode_portable_posix_path(raw)
                self.assertTrue(any(row["path"] == encoded for row in rows))
                self.assertEqual(special_payloads[raw], runtime.joinpath(*raw.split("/")).read_bytes())
            installed = root / "installed-v7"
            install_result = subprocess.run([sys.executable, str(SCRIPT), "--runtime-dir", str(v8_runtime),
                "--lock-file", str(lock_path), "--lock-sha256", sha(lock_path.read_bytes()),
                "--install-dir", str(installed)], capture_output=True, text=True)
            self.assertEqual(install_result.returncode, 0, install_result.stderr)
            installed_lock = json.loads((installed / installer.LOCK_NAME).read_text(encoding="utf-8"))
            installed_rows = {row["path"]: row for row in installed_lock["files"]}
            for raw in special_paths:
                encoded = installer._PUBLISHER.encode_portable_posix_path(raw)
                self.assertIn(encoded, installed_rows)
                self.assertEqual(special_payloads[raw],
                                 (installed / "runtime").joinpath(*raw.split("/")).read_bytes())

            malformed = dict(lock)
            malformed_rows = [dict(row) for row in rows]
            special_row = next(row for row in malformed_rows if "%5C" in row["path"])
            special_row["path"] = special_row["path"].replace("%5C", "%5c")
            malformed["files"] = malformed_rows
            malformed_path = root / "malformed-v7-lock.json"
            malformed_path.write_text(json.dumps(malformed, separators=(",", ":")), encoding="utf-8")
            with self.assertRaisesRegex(ValueError, "percent-encoded"):
                installer.verify(v8_runtime, malformed_path, sha(malformed_path.read_bytes()))

            with self.assertRaisesRegex(ValueError, "Python closure omits executable usr/bin/python3"):
                installer.verify_v6_package_file_inventory(v8_runtime, system,
                    {"filePaths": ["usr/lib/python3.14/encodings/rot_13.py"]}, rows, encoded_paths=True)
            interpreter_route_row = next(row for row in rows if row["path"] == "usr/bin/python3")
            interpreter_route_row["executable"] = False
            with self.assertRaisesRegex(ValueError, "Python executable mode violates route policy: usr/bin/python3"):
                installer.verify_v6_package_file_inventory(v8_runtime, system,
                    verified["components"]["python"], rows, encoded_paths=True)
            interpreter_route_row["executable"] = True
            stdlib_route_row = next(row for row in rows if row["path"] == stdlib_row["path"])
            stdlib_route_row["executable"] = True
            with self.assertRaisesRegex(ValueError,
                    "Python executable mode violates route policy: usr/lib/python3.14/encodings/rot_13.py"):
                installer.verify_v6_package_file_inventory(v8_runtime, system,
                    verified["components"]["python"], rows, encoded_paths=True)
            stdlib_route_row["executable"] = False

            inventory_path = runtime / installer.SYSTEM_PACKAGE_FILE_INVENTORY_PATH
            inventory_route_row = next(row for row in rows if row["path"] ==
                                       installer.SYSTEM_PACKAGE_FILE_INVENTORY_PATH)
            python_component = verified["components"]["python"]
            system_inventory_rows = sorted(
                [next(row for row in package_files if row["path"] == path)
                 for path in ["usr/bin/demo", *special_paths]],
                key=lambda row: row["path"].encode("utf-8"))

            def write_inventory(files):
                inventory_doc = {"schema": installer.SYSTEM_PACKAGE_FILE_INVENTORY_SCHEMA,
                    "distribution": "ubuntu", "release": "26.04", "architecture": "amd64", "files": files}
                encoded = json.dumps(inventory_doc, ensure_ascii=False, separators=(",", ":")).encode()
                inventory_path.write_bytes(encoded)
                inventory_route_row["bytes"] = len(encoded)
                inventory_route_row["sha256"] = sha(encoded)
                system["packageFileInventorySha256"] = sha(encoded)
                system["treeSha256"] = sha(json.dumps(files, ensure_ascii=False, separators=(",", ":")).encode())

            write_inventory(system_inventory_rows)
            with self.assertRaisesRegex(ValueError, "Python file is not covered by the package-file inventory"):
                installer.verify_v6_package_file_inventory(runtime, system, python_component, rows, encoded_paths=True)
            wrong_python_row = dict(python_row, sha256="0" * 64)
            write_inventory(sorted([*system_inventory_rows, wrong_python_row],
                                   key=lambda row: row["path"].encode("utf-8")))
            with self.assertRaisesRegex(ValueError, "Python file is not covered by the package-file inventory"):
                installer.verify_v6_package_file_inventory(runtime, system, python_component, rows, encoded_paths=True)
            write_inventory(package_files)

            system_lock_path = runtime / installer.SYSTEM_LOCK_PATH
            system_lock_path.write_text(json.dumps([{"path": "usr/bin/cw-cgroup-dir", "length": 3,
                "sha256": sha(acquired)}], separators=(",", ":")), encoding="utf-8")
            with self.assertRaisesRegex(ValueError, "not covered by the package-file inventory"):
                installer.verify_v6_package_file_inventory(runtime, verified["components"]["system"],
                                                           python_component, rows, encoded_paths=True)
            system_lock_path.write_bytes(system_lock_bytes)

            lock["components"]["system"]["sourceSnapshotSha256"] = "0" * 64
            lock_path.write_text(json.dumps(lock, separators=(",", ":")), encoding="utf-8")
            with self.assertRaisesRegex(ValueError, "source evidence receipt pins disagree"):
                installer.verify(v8_runtime, lock_path, sha(lock_path.read_bytes()))

    def test_v4_system_receipt_v2_validates_explicit_dangling_man_omissions(self):
        def verify_case(mutate=None, add_target=False):
            with tempfile.TemporaryDirectory() as temporary:
                root = Path(temporary)
                runtime = root / "runtime"
                payload = b"tool"
                package_path = runtime / "usr/bin/demo"
                package_path.parent.mkdir(parents=True)
                package_path.write_bytes(payload)
                package_row = {"path": "usr/bin/demo", "bytes": len(payload),
                               "sha256": sha(payload), "executable": False}
                system_rows = [{"path": "usr/bin/demo", "length": len(payload), "sha256": sha(payload)}]
                lock_bytes = json.dumps(system_rows, separators=(",", ":")).encode()
                archive_hash = "f" * 64
                manifest = {"schema": "circuitweave.csharp-hls-route-system-runtime-inputs/v1",
                            "distribution": "ubuntu", "release": "24.04", "architecture": "amd64",
                            "packages": [{"name": "manpages", "version": "1.0-1", "architecture": "amd64",
                                          "fileName": "manpages_1.0-1_amd64.deb", "url": "https://example.invalid/man.deb",
                                          "sha256": archive_hash}]}
                manifest_bytes = json.dumps(manifest, separators=(",", ":")).encode()
                omission = {"path": "usr/share/man/man1/demo.1", "target": "../man7/demo.7",
                            "package": {"name": "manpages", "version": "1.0-1", "architecture": "amd64",
                                        "fileName": "manpages_1.0-1_amd64.deb", "archiveSha256": archive_hash}}
                receipt = {"schema": installer.SYSTEM_ACQUISITION_V2,
                           "manifestSha256": sha(manifest_bytes), "distribution": "ubuntu", "release": "24.04",
                           "architecture": "amd64", "dpkgDebVersion": "dpkg-deb test", "treeSha256": "e" * 64,
                           "fileCount": 1, "totalBytes": len(payload), "packages": [{
                               "name": "manpages", "version": "1.0-1", "architecture": "amd64",
                               "fileName": "manpages_1.0-1_amd64.deb", "archiveSha256": archive_hash,
                               "fileCount": 1, "expandedBytes": len(payload)}],
                           "omittedDanglingManSymlinkCount": 1, "omittedDanglingManSymlinks": [omission]}
                if mutate:
                    mutate(receipt)
                provenance = {
                    installer.SYSTEM_LOCK_PATH: lock_bytes,
                    installer.SYSTEM_MANIFEST_PATH: manifest_bytes,
                    installer.SYSTEM_RECEIPT_PATH: (json.dumps(receipt, separators=(",", ":")) + "\n").encode(),
                }
                rows = [package_row]
                for relative, data in provenance.items():
                    path = runtime / relative
                    path.parent.mkdir(parents=True, exist_ok=True)
                    path.write_bytes(data)
                    rows.append({"path": relative, "bytes": len(data), "sha256": sha(data), "executable": False})
                rows_by_path = {row["path"]: row for row in rows}
                component = {"lockSha256": sha(lock_bytes), "lockPath": installer.SYSTEM_LOCK_PATH,
                             "manifestSha256": sha(manifest_bytes), "manifestPath": installer.SYSTEM_MANIFEST_PATH,
                             "receiptSha256": sha(provenance[installer.SYSTEM_RECEIPT_PATH]),
                             "receiptPath": installer.SYSTEM_RECEIPT_PATH, "treeSha256": "e" * 64,
                             "distribution": "ubuntu", "release": "24.04", "architecture": "amd64"}
                if add_target:
                    target = runtime / "usr/share/man/man7/demo.7"
                    target.parent.mkdir(parents=True)
                    target.write_bytes(b"present")
                installer.verify_v4_system_provenance(runtime, component, rows)

        verify_case()
        with self.assertRaisesRegex(ValueError, "reason does not match"):
            verify_case(lambda receipt: receipt["omittedDanglingManSymlinks"][0].update(path="usr/bin/demo"))
        with self.assertRaisesRegex(ValueError, "does not match manifest"):
            verify_case(lambda receipt: receipt["omittedDanglingManSymlinks"][0]["package"].update(archiveSha256="0" * 64))
        with self.assertRaisesRegex(ValueError, "links/count"):
            verify_case(lambda receipt: receipt.update(omittedDanglingManSymlinkCount=2))
        with self.assertRaisesRegex(ValueError, "present target"):
            verify_case(add_target=True)

    def test_v4_system_receipt_v3_validates_doc_directory_aliases(self):
        def verify_case(path="usr/share/doc/libgcc-s1", target_kind="directory"):
            with tempfile.TemporaryDirectory() as temporary:
                root = Path(temporary)
                runtime = root / "runtime"
                tool = runtime / "usr/bin/demo"
                tool.parent.mkdir(parents=True)
                tool.write_bytes(b"tool")
                doc = runtime / "usr/share/doc/gcc-16-base"
                doc.mkdir(parents=True)
                payload = b"copyright"
                (doc / "copyright").write_bytes(payload)
                if target_kind == "file":
                    shutil.rmtree(doc)
                    doc.write_bytes(b"not-directory")
                elif target_kind == "absent":
                    shutil.rmtree(doc)
                archive_hash = "f" * 64
                packages = [
                    {"name": "libgcc-s1", "version": "16.1", "architecture": "amd64",
                     "fileName": "libgcc-s1.deb", "url": "https://example.invalid/libgcc.deb", "sha256": archive_hash},
                    {"name": "gcc-16-base", "version": "16.1", "architecture": "amd64",
                     "fileName": "gcc-16-base.deb", "url": "https://example.invalid/gcc-base.deb", "sha256": "e" * 64},
                ]
                manifest = {"schema": "circuitweave.csharp-hls-route-system-runtime-inputs/v1",
                            "distribution": "ubuntu", "release": "24.04", "architecture": "amd64",
                            "packages": packages}
                manifest_bytes = json.dumps(manifest, separators=(",", ":")).encode()
                system_rows = [{"path": "usr/bin/demo", "length": len(b"tool"), "sha256": sha(b"tool")}]
                if target_kind == "directory":
                    system_rows.append({"path": "usr/share/doc/gcc-16-base/copyright",
                                        "length": len(payload), "sha256": sha(payload)})
                lock_bytes = json.dumps(system_rows, separators=(",", ":")).encode()
                omission = {"path": path, "target": "/usr/share/doc/gcc-16-base", "reason": "directory-alias",
                            "package": {"name": "libgcc-s1", "version": "16.1", "architecture": "amd64",
                                        "fileName": "libgcc-s1.deb", "archiveSha256": archive_hash}}
                receipt = {"schema": installer.SYSTEM_ACQUISITION_V3,
                           "manifestSha256": sha(manifest_bytes), "distribution": "ubuntu", "release": "24.04",
                           "architecture": "amd64", "dpkgDebVersion": "dpkg-deb test", "treeSha256": "a" * 64,
                           "fileCount": len(system_rows), "totalBytes": sum(r["length"] for r in system_rows),
                           "packages": [
                               {"name": "libgcc-s1", "version": "16.1", "architecture": "amd64",
                                "fileName": "libgcc-s1.deb", "archiveSha256": archive_hash,
                                "fileCount": 0, "expandedBytes": 0},
                               {"name": "gcc-16-base", "version": "16.1", "architecture": "amd64",
                                "fileName": "gcc-16-base.deb", "archiveSha256": "e" * 64,
                                "fileCount": len(system_rows), "expandedBytes": sum(r["length"] for r in system_rows)}],
                           "omittedSymlinkCount": 1, "omittedSymlinks": [omission]}
                provenance = {
                    installer.SYSTEM_LOCK_PATH: lock_bytes,
                    installer.SYSTEM_MANIFEST_PATH: manifest_bytes,
                    installer.SYSTEM_RECEIPT_PATH: (json.dumps(receipt, separators=(",", ":")) + "\n").encode(),
                }
                rows = [{"path": item["path"], "bytes": item["length"],
                         "sha256": item["sha256"], "executable": False} for item in system_rows]
                for relative, data in provenance.items():
                    artifact = runtime / relative
                    artifact.parent.mkdir(parents=True, exist_ok=True)
                    artifact.write_bytes(data)
                    rows.append({"path": relative, "bytes": len(data), "sha256": sha(data), "executable": False})
                component = {"lockSha256": sha(lock_bytes), "lockPath": installer.SYSTEM_LOCK_PATH,
                             "manifestSha256": sha(manifest_bytes), "manifestPath": installer.SYSTEM_MANIFEST_PATH,
                             "receiptSha256": sha(provenance[installer.SYSTEM_RECEIPT_PATH]),
                             "receiptPath": installer.SYSTEM_RECEIPT_PATH, "treeSha256": "a" * 64,
                             "distribution": "ubuntu", "release": "24.04", "architecture": "amd64"}
                installer.verify_v4_system_provenance(runtime, component, rows)

        verify_case()
        with self.assertRaisesRegex(ValueError, "reason does not match"):
            verify_case(path="usr/share/man/libgcc-s1")
        verify_case(target_kind="absent")
        with self.assertRaisesRegex(ValueError, "not a directory"):
            verify_case(target_kind="file")

    def test_v4_system_receipt_v4_validates_exact_systemd_config_alias(self):
        def verify_case(path="etc/modules-load.d/modules.conf", target="../modules",
                        package_name="systemd", add_target=False):
            with tempfile.TemporaryDirectory() as temporary:
                root = Path(temporary)
                runtime = root / "runtime"
                tool = runtime / "usr/bin/demo"
                tool.parent.mkdir(parents=True)
                tool.write_bytes(b"tool")
                archive_hash = "f" * 64
                manifest = {"schema": "circuitweave.csharp-hls-route-system-runtime-inputs/v1",
                            "distribution": "ubuntu", "release": "24.04", "architecture": "amd64",
                            "packages": [{"name": "systemd", "version": "257.5-1", "architecture": "amd64",
                                          "fileName": "systemd_257.5-1_amd64.deb", "url": "https://example.invalid/systemd.deb",
                                          "sha256": archive_hash}]}
                manifest_bytes = json.dumps(manifest, separators=(",", ":")).encode()
                system_rows = [{"path": "usr/bin/demo", "length": len(b"tool"), "sha256": sha(b"tool")}]
                lock_bytes = json.dumps(system_rows, separators=(",", ":")).encode()
                omission = {"path": path, "target": target, "reason": "unowned-system-config-alias",
                            "package": {"name": package_name, "version": "257.5-1", "architecture": "amd64",
                                        "fileName": "systemd_257.5-1_amd64.deb", "archiveSha256": archive_hash}}
                receipt = {"schema": installer.SYSTEM_ACQUISITION_V4,
                           "manifestSha256": sha(manifest_bytes), "distribution": "ubuntu", "release": "24.04",
                           "architecture": "amd64", "dpkgDebVersion": "dpkg-deb test", "treeSha256": "a" * 64,
                           "fileCount": 1, "totalBytes": len(b"tool"), "packages": [{
                               "name": "systemd", "version": "257.5-1", "architecture": "amd64",
                               "fileName": "systemd_257.5-1_amd64.deb", "archiveSha256": archive_hash,
                               "fileCount": 1, "expandedBytes": len(b"tool")}],
                           "omittedSymlinkCount": 1, "omittedSymlinks": [omission]}
                provenance = {
                    installer.SYSTEM_LOCK_PATH: lock_bytes,
                    installer.SYSTEM_MANIFEST_PATH: manifest_bytes,
                    installer.SYSTEM_RECEIPT_PATH: (json.dumps(receipt, separators=(",", ":")) + "\n").encode(),
                }
                rows = [{"path": "usr/bin/demo", "bytes": len(b"tool"), "sha256": sha(b"tool"), "executable": False}]
                for relative, data in provenance.items():
                    path_obj = runtime / relative
                    path_obj.parent.mkdir(parents=True, exist_ok=True)
                    path_obj.write_bytes(data)
                    rows.append({"path": relative, "bytes": len(data), "sha256": sha(data), "executable": False})
                component = {"lockSha256": sha(lock_bytes), "lockPath": installer.SYSTEM_LOCK_PATH,
                             "manifestSha256": sha(manifest_bytes), "manifestPath": installer.SYSTEM_MANIFEST_PATH,
                             "receiptSha256": sha(provenance[installer.SYSTEM_RECEIPT_PATH]),
                             "receiptPath": installer.SYSTEM_RECEIPT_PATH, "treeSha256": "a" * 64,
                             "distribution": "ubuntu", "release": "24.04", "architecture": "amd64"}
                if add_target:
                    target_path = runtime / "etc/modules"
                    target_path.parent.mkdir(parents=True)
                    target_path.write_bytes(b"present")
                installer.verify_v4_system_provenance(runtime, component, rows)

        verify_case()
        for kwargs in (
            {"path": "etc/modules-load.d/other.conf"},
            {"target": "../other"},
            {"package_name": "systemd-extra"},
        ):
            with self.assertRaisesRegex(ValueError, "reason does not match"):
                verify_case(**kwargs)
        with self.assertRaisesRegex(ValueError, "present target"):
            verify_case(add_target=True)

    def test_v5_system_receipt_accepts_exact_systemd_dev_null_alias_set(self):
        def verify_case(paths=None, target="/dev/null", package_name="systemd"):
            with tempfile.TemporaryDirectory() as temporary:
                root = Path(temporary)
                runtime = root / "runtime"
                tool = runtime / "usr/bin/demo"
                tool.parent.mkdir(parents=True)
                tool.write_bytes(b"tool")
                archive_hash = "f" * 64
                manifest = {"schema": "circuitweave.csharp-hls-route-system-runtime-inputs/v1",
                            "distribution": "ubuntu", "release": "24.04", "architecture": "amd64",
                            "packages": [{"name": "systemd", "version": "257.5-1", "architecture": "amd64",
                                          "fileName": "systemd_257.5-1_amd64.deb", "url": "https://example.invalid/systemd.deb",
                                          "sha256": archive_hash}]}
                manifest_bytes = json.dumps(manifest, separators=(",", ":")).encode()
                lock_bytes = json.dumps([{"path": "usr/bin/demo", "length": 4, "sha256": sha(b"tool")}],
                                        separators=(",", ":")).encode()
                selected = sorted(installer.SYSTEMD_MASK_ALIASES) if paths is None else paths
                omissions = [{"path": path, "target": target, "reason": "masked-device-alias",
                              "package": {"name": package_name, "version": "257.5-1", "architecture": "amd64",
                                          "fileName": "systemd_257.5-1_amd64.deb", "archiveSha256": archive_hash}}
                             for path in selected]
                receipt = {"schema": installer.SYSTEM_ACQUISITION_V5,
                           "manifestSha256": sha(manifest_bytes), "distribution": "ubuntu", "release": "24.04",
                           "architecture": "amd64", "dpkgDebVersion": "dpkg-deb test", "treeSha256": "a" * 64,
                           "fileCount": 1, "totalBytes": 4, "packages": [{
                               "name": "systemd", "version": "257.5-1", "architecture": "amd64",
                               "fileName": "systemd_257.5-1_amd64.deb", "archiveSha256": archive_hash,
                               "fileCount": 1, "expandedBytes": 4}],
                           "omittedSymlinkCount": len(omissions), "omittedSymlinks": omissions}
                provenance = {
                    installer.SYSTEM_LOCK_PATH: lock_bytes,
                    installer.SYSTEM_MANIFEST_PATH: manifest_bytes,
                    installer.SYSTEM_RECEIPT_PATH: (json.dumps(receipt, separators=(",", ":")) + "\n").encode(),
                }
                rows = [{"path": "usr/bin/demo", "bytes": 4, "sha256": sha(b"tool"), "executable": False}]
                for relative, data in provenance.items():
                    path_obj = runtime / relative
                    path_obj.parent.mkdir(parents=True, exist_ok=True)
                    path_obj.write_bytes(data)
                    rows.append({"path": relative, "bytes": len(data), "sha256": sha(data), "executable": False})
                component = {"lockSha256": sha(lock_bytes), "lockPath": installer.SYSTEM_LOCK_PATH,
                             "manifestSha256": sha(manifest_bytes), "manifestPath": installer.SYSTEM_MANIFEST_PATH,
                             "receiptSha256": sha(provenance[installer.SYSTEM_RECEIPT_PATH]),
                             "receiptPath": installer.SYSTEM_RECEIPT_PATH, "treeSha256": "a" * 64,
                             "distribution": "ubuntu", "release": "24.04", "architecture": "amd64"}
                installer.verify_v4_system_provenance(runtime, component, rows)

        verify_case()
        for path, target, package_name in (
            ("usr/lib/systemd/system/near.service", "/dev/null", "systemd"),
            (sorted(installer.SYSTEMD_MASK_ALIASES)[0], "/dev/zero", "systemd"),
            (sorted(installer.SYSTEMD_MASK_ALIASES)[0], "/dev/null", "systemd-extra"),
        ):
            with self.assertRaisesRegex(ValueError, "reason does not match"):
                verify_case(paths=[path], target=target, package_name=package_name)

    def test_v8_system_receipt_accepts_bounded_exact_coreutils_locale_aliases(self):
        def verify_case(locales=("en", "pt_BR"), path_template="usr/share/locale/{}/LC_TIME/coreutils.mo",
                        target="../LC_MESSAGES/coreutils.mo", package_name="gnu-coreutils", add_target=False):
            with tempfile.TemporaryDirectory() as temporary:
                root = Path(temporary)
                runtime = root / "runtime"
                tool = runtime / "usr/bin/demo"
                tool.parent.mkdir(parents=True)
                tool.write_bytes(b"tool")
                archive_hash = "e" * 64
                manifest = {"schema": "circuitweave.csharp-hls-route-system-runtime-inputs/v1",
                            "distribution": "ubuntu", "release": "24.04", "architecture": "amd64",
                            "packages": [{"name": "gnu-coreutils", "version": "9.5-1", "architecture": "amd64",
                                          "fileName": "gnu-coreutils_9.5-1_amd64.deb", "url": "https://example.invalid/coreutils.deb",
                                          "sha256": archive_hash}]}
                manifest_bytes = json.dumps(manifest, separators=(",", ":")).encode()
                lock_bytes = json.dumps([{"path": "usr/bin/demo", "length": 4, "sha256": sha(b"tool")}],
                                        separators=(",", ":")).encode()
                omissions = [{"path": path_template.format(locale), "target": target,
                              "reason": "locale-catalog-alias",
                              "package": {"name": package_name, "version": "9.5-1", "architecture": "amd64",
                                          "fileName": "gnu-coreutils_9.5-1_amd64.deb", "archiveSha256": archive_hash}}
                             for locale in locales]
                receipt = {"schema": installer.SYSTEM_ACQUISITION_V8,
                           "manifestSha256": sha(manifest_bytes), "distribution": "ubuntu", "release": "24.04",
                           "architecture": "amd64", "dpkgDebVersion": "dpkg-deb test", "treeSha256": "a" * 64,
                           "fileCount": 1, "totalBytes": 4, "packages": [{
                               "name": "gnu-coreutils", "version": "9.5-1", "architecture": "amd64",
                               "fileName": "gnu-coreutils_9.5-1_amd64.deb", "archiveSha256": archive_hash,
                               "fileCount": 1, "expandedBytes": 4}],
                           "omittedSymlinkCount": len(omissions), "omittedSymlinks": omissions}
                provenance = {
                    installer.SYSTEM_LOCK_PATH: lock_bytes,
                    installer.SYSTEM_MANIFEST_PATH: manifest_bytes,
                    installer.SYSTEM_RECEIPT_PATH: (json.dumps(receipt, separators=(",", ":")) + "\n").encode(),
                }
                rows = [{"path": "usr/bin/demo", "bytes": 4, "sha256": sha(b"tool"), "executable": False}]
                for relative, data in provenance.items():
                    path_obj = runtime / relative
                    path_obj.parent.mkdir(parents=True, exist_ok=True)
                    path_obj.write_bytes(data)
                    rows.append({"path": relative, "bytes": len(data), "sha256": sha(data), "executable": False})
                component = {"lockSha256": sha(lock_bytes), "lockPath": installer.SYSTEM_LOCK_PATH,
                             "manifestSha256": sha(manifest_bytes), "manifestPath": installer.SYSTEM_MANIFEST_PATH,
                             "receiptSha256": sha(provenance[installer.SYSTEM_RECEIPT_PATH]),
                             "receiptPath": installer.SYSTEM_RECEIPT_PATH, "treeSha256": "a" * 64,
                             "distribution": "ubuntu", "release": "24.04", "architecture": "amd64"}
                if add_target:
                    target_file = runtime / "usr/share/locale/en/LC_MESSAGES/coreutils.mo"
                    target_file.parent.mkdir(parents=True)
                    target_file.write_bytes(b"present")
                installer.verify_v4_system_provenance(runtime, component, rows)

        verify_case()
        for kwargs in ({"locales": ("en_US",)}, {"locales": ("en",), "target": "../LC_MESSAGES/other.mo"},
                       {"locales": ("en",), "package_name": "coreutils"}):
            with self.assertRaisesRegex(ValueError, "reason does not match"):
                verify_case(**kwargs)
        overbound = tuple(chr(97 + index // 26) + chr(97 + index % 26) for index in range(65))
        with self.assertRaisesRegex(ValueError, "locale catalog omission count"):
            verify_case(locales=overbound)
        with self.assertRaisesRegex(ValueError, "present target"):
            verify_case(locales=("en",), add_target=True)

    def test_v7_system_receipt_requires_exact_unowned_environment_alias(self):
        def verify_case(path="usr/lib/environment.d/99-environment.conf", target="/etc/environment",
                        package_name="systemd", add_target=False):
            with tempfile.TemporaryDirectory() as temporary:
                root = Path(temporary)
                runtime = root / "runtime"
                tool = runtime / "usr/bin/demo"
                tool.parent.mkdir(parents=True)
                tool.write_bytes(b"tool")
                archive_hash = "f" * 64
                manifest = {"schema": "circuitweave.csharp-hls-route-system-runtime-inputs/v1",
                            "distribution": "ubuntu", "release": "24.04", "architecture": "amd64",
                            "packages": [{"name": "systemd", "version": "257.5-1", "architecture": "amd64",
                                          "fileName": "systemd_257.5-1_amd64.deb", "url": "https://example.invalid/systemd.deb",
                                          "sha256": archive_hash}]}
                manifest_bytes = json.dumps(manifest, separators=(",", ":")).encode()
                lock_bytes = json.dumps([{"path": "usr/bin/demo", "length": 4, "sha256": sha(b"tool")}],
                                        separators=(",", ":")).encode()
                omission = {"path": path, "target": target, "reason": "unowned-system-config-alias",
                            "package": {"name": package_name, "version": "257.5-1", "architecture": "amd64",
                                        "fileName": "systemd_257.5-1_amd64.deb", "archiveSha256": archive_hash}}
                receipt = {"schema": installer.SYSTEM_ACQUISITION_V7,
                           "manifestSha256": sha(manifest_bytes), "distribution": "ubuntu", "release": "24.04",
                           "architecture": "amd64", "dpkgDebVersion": "dpkg-deb test", "treeSha256": "a" * 64,
                           "fileCount": 1, "totalBytes": 4, "packages": [{
                               "name": "systemd", "version": "257.5-1", "architecture": "amd64",
                               "fileName": "systemd_257.5-1_amd64.deb", "archiveSha256": archive_hash,
                               "fileCount": 1, "expandedBytes": 4}],
                           "omittedSymlinkCount": 1, "omittedSymlinks": [omission]}
                provenance = {
                    installer.SYSTEM_LOCK_PATH: lock_bytes,
                    installer.SYSTEM_MANIFEST_PATH: manifest_bytes,
                    installer.SYSTEM_RECEIPT_PATH: (json.dumps(receipt, separators=(",", ":")) + "\n").encode(),
                }
                rows = [{"path": "usr/bin/demo", "bytes": 4, "sha256": sha(b"tool"), "executable": False}]
                for relative, data in provenance.items():
                    path_obj = runtime / relative
                    path_obj.parent.mkdir(parents=True, exist_ok=True)
                    path_obj.write_bytes(data)
                    rows.append({"path": relative, "bytes": len(data), "sha256": sha(data), "executable": False})
                component = {"lockSha256": sha(lock_bytes), "lockPath": installer.SYSTEM_LOCK_PATH,
                             "manifestSha256": sha(manifest_bytes), "manifestPath": installer.SYSTEM_MANIFEST_PATH,
                             "receiptSha256": sha(provenance[installer.SYSTEM_RECEIPT_PATH]),
                             "receiptPath": installer.SYSTEM_RECEIPT_PATH, "treeSha256": "a" * 64,
                             "distribution": "ubuntu", "release": "24.04", "architecture": "amd64"}
                if add_target:
                    target_file = runtime / "etc/environment"
                    target_file.parent.mkdir(parents=True)
                    target_file.write_bytes(b"machine")
                installer.verify_v4_system_provenance(runtime, component, rows)

        verify_case()
        for kwargs in ({"path": "usr/lib/environment.d/other.conf"}, {"target": "/etc/other"},
                       {"package_name": "systemd-extra"}):
            with self.assertRaisesRegex(ValueError, "reason does not match"):
                verify_case(**kwargs)
        with self.assertRaisesRegex(ValueError, "present target"):
            verify_case(add_target=True)

    def test_v6_system_receipt_requires_exact_systemd_user_directory_target(self):
        def verify_case(path="etc/xdg/systemd/user", target="../../systemd/user", package_name="systemd",
                        target_kind="directory"):
            with tempfile.TemporaryDirectory() as temporary:
                root = Path(temporary)
                runtime = root / "runtime"
                tool = runtime / "usr/bin/demo"
                tool.parent.mkdir(parents=True)
                tool.write_bytes(b"tool")
                if target_kind == "directory":
                    (runtime / "etc/systemd/user").mkdir(parents=True)
                elif target_kind == "file":
                    target_file = runtime / "etc/systemd/user"
                    target_file.parent.mkdir(parents=True)
                    target_file.write_bytes(b"not-directory")
                archive_hash = "f" * 64
                manifest = {"schema": "circuitweave.csharp-hls-route-system-runtime-inputs/v1",
                            "distribution": "ubuntu", "release": "24.04", "architecture": "amd64",
                            "packages": [{"name": "systemd", "version": "257.5-1", "architecture": "amd64",
                                          "fileName": "systemd_257.5-1_amd64.deb", "url": "https://example.invalid/systemd.deb",
                                          "sha256": archive_hash}]}
                manifest_bytes = json.dumps(manifest, separators=(",", ":")).encode()
                lock_bytes = json.dumps([{"path": "usr/bin/demo", "length": 4, "sha256": sha(b"tool")}],
                                        separators=(",", ":")).encode()
                omission = {"path": path, "target": target, "reason": "systemd-user-directory-alias",
                            "package": {"name": package_name, "version": "257.5-1", "architecture": "amd64",
                                        "fileName": "systemd_257.5-1_amd64.deb", "archiveSha256": archive_hash}}
                receipt = {"schema": installer.SYSTEM_ACQUISITION_V6,
                           "manifestSha256": sha(manifest_bytes), "distribution": "ubuntu", "release": "24.04",
                           "architecture": "amd64", "dpkgDebVersion": "dpkg-deb test", "treeSha256": "a" * 64,
                           "fileCount": 1, "totalBytes": 4, "packages": [{
                               "name": "systemd", "version": "257.5-1", "architecture": "amd64",
                               "fileName": "systemd_257.5-1_amd64.deb", "archiveSha256": archive_hash,
                               "fileCount": 1, "expandedBytes": 4}],
                           "omittedSymlinkCount": 1, "omittedSymlinks": [omission]}
                provenance = {
                    installer.SYSTEM_LOCK_PATH: lock_bytes,
                    installer.SYSTEM_MANIFEST_PATH: manifest_bytes,
                    installer.SYSTEM_RECEIPT_PATH: (json.dumps(receipt, separators=(",", ":")) + "\n").encode(),
                }
                rows = [{"path": "usr/bin/demo", "bytes": 4, "sha256": sha(b"tool"), "executable": False}]
                for relative, data in provenance.items():
                    path_obj = runtime / relative
                    path_obj.parent.mkdir(parents=True, exist_ok=True)
                    path_obj.write_bytes(data)
                    rows.append({"path": relative, "bytes": len(data), "sha256": sha(data), "executable": False})
                component = {"lockSha256": sha(lock_bytes), "lockPath": installer.SYSTEM_LOCK_PATH,
                             "manifestSha256": sha(manifest_bytes), "manifestPath": installer.SYSTEM_MANIFEST_PATH,
                             "receiptSha256": sha(provenance[installer.SYSTEM_RECEIPT_PATH]),
                             "receiptPath": installer.SYSTEM_RECEIPT_PATH, "treeSha256": "a" * 64,
                             "distribution": "ubuntu", "release": "24.04", "architecture": "amd64"}
                installer.verify_v4_system_provenance(runtime, component, rows)

        verify_case()
        for kwargs in ({"path": "etc/xdg/systemd/other"}, {"target": "../../systemd/other"},
                       {"package_name": "systemd-extra"}):
            with self.assertRaisesRegex(ValueError, "reason does not match"):
                verify_case(**kwargs)
        with self.assertRaisesRegex(ValueError, "not a directory"):
            verify_case(target_kind="file")

    def test_v4_system_receipt_v4_validates_exact_systemd_config_alias(self):
        def verify_case(path="etc/modules-load.d/modules.conf", target="../modules",
                        package_name="systemd", add_target=False):
            with tempfile.TemporaryDirectory() as temporary:
                root = Path(temporary)
                runtime = root / "runtime"
                tool = runtime / "usr/bin/demo"
                tool.parent.mkdir(parents=True)
                tool.write_bytes(b"tool")
                archive_hash = "f" * 64
                manifest = {"schema": "circuitweave.csharp-hls-route-system-runtime-inputs/v1",
                            "distribution": "ubuntu", "release": "24.04", "architecture": "amd64",
                            "packages": [{"name": "systemd", "version": "257.5-1", "architecture": "amd64",
                                          "fileName": "systemd_257.5-1_amd64.deb", "url": "https://example.invalid/systemd.deb",
                                          "sha256": archive_hash}]}
                manifest_bytes = json.dumps(manifest, separators=(",", ":")).encode()
                system_rows = [{"path": "usr/bin/demo", "length": len(b"tool"), "sha256": sha(b"tool")}]
                lock_bytes = json.dumps(system_rows, separators=(",", ":")).encode()
                omission = {"path": path, "target": target, "reason": "unowned-system-config-alias",
                            "package": {"name": package_name, "version": "257.5-1", "architecture": "amd64",
                                        "fileName": "systemd_257.5-1_amd64.deb", "archiveSha256": archive_hash}}
                receipt = {"schema": installer.SYSTEM_ACQUISITION_V4,
                           "manifestSha256": sha(manifest_bytes), "distribution": "ubuntu", "release": "24.04",
                           "architecture": "amd64", "dpkgDebVersion": "dpkg-deb test", "treeSha256": "a" * 64,
                           "fileCount": 1, "totalBytes": len(b"tool"), "packages": [{
                               "name": "systemd", "version": "257.5-1", "architecture": "amd64",
                               "fileName": "systemd_257.5-1_amd64.deb", "archiveSha256": archive_hash,
                               "fileCount": 1, "expandedBytes": len(b"tool")}],
                           "omittedSymlinkCount": 1, "omittedSymlinks": [omission]}
                provenance = {
                    installer.SYSTEM_LOCK_PATH: lock_bytes,
                    installer.SYSTEM_MANIFEST_PATH: manifest_bytes,
                    installer.SYSTEM_RECEIPT_PATH: (json.dumps(receipt, separators=(",", ":")) + "\n").encode(),
                }
                rows = [{"path": "usr/bin/demo", "bytes": len(b"tool"), "sha256": sha(b"tool"), "executable": False}]
                for relative, data in provenance.items():
                    path_obj = runtime / relative
                    path_obj.parent.mkdir(parents=True, exist_ok=True)
                    path_obj.write_bytes(data)
                    rows.append({"path": relative, "bytes": len(data), "sha256": sha(data), "executable": False})
                component = {"lockSha256": sha(lock_bytes), "lockPath": installer.SYSTEM_LOCK_PATH,
                             "manifestSha256": sha(manifest_bytes), "manifestPath": installer.SYSTEM_MANIFEST_PATH,
                             "receiptSha256": sha(provenance[installer.SYSTEM_RECEIPT_PATH]),
                             "receiptPath": installer.SYSTEM_RECEIPT_PATH, "treeSha256": "a" * 64,
                             "distribution": "ubuntu", "release": "24.04", "architecture": "amd64"}
                if add_target:
                    target_path = runtime / "etc/modules"
                    target_path.parent.mkdir(parents=True)
                    target_path.write_bytes(b"present")
                installer.verify_v4_system_provenance(runtime, component, rows)

        verify_case()
        for kwargs in (
            {"path": "etc/modules-load.d/other.conf"},
            {"target": "../other"},
            {"package_name": "systemd-extra"},
        ):
            with self.assertRaisesRegex(ValueError, "reason does not match"):
                verify_case(**kwargs)
        with self.assertRaisesRegex(ValueError, "present target"):
            verify_case(add_target=True)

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

    def test_linux_unsupported_renameat2_uses_windows_same_volume_fallback(self):
        source = Path("/mnt/c/route-stage")
        destination = Path("/mnt/c/route-installed")

        def unsupported(*_args):
            ctypes.set_errno(errno.EINVAL)
            return -1

        libc = type("Libc", (), {"renameat2": staticmethod(unsupported)})()
        with mock.patch.object(installer.sys, "platform", "linux"), \
             mock.patch.object(installer.ctypes, "CDLL", return_value=libc), \
             mock.patch.object(installer, "windows_noreplace_move") as move:
            installer.rename_noreplace(source, destination)
        move.assert_called_once_with(source, destination)

    def test_linux_renameat2_does_not_fallback_on_existing_destination_or_other_errors(self):
        source = Path("/mnt/c/route-stage")
        destination = Path("/mnt/c/route-installed")
        for error in (errno.EEXIST, errno.EPERM):
            def refused(*_args, error=error):
                ctypes.set_errno(error)
                return -1

            libc = type("Libc", (), {"renameat2": staticmethod(refused)})()
            with self.subTest(error=error), \
                 mock.patch.object(installer.sys, "platform", "linux"), \
                 mock.patch.object(installer.ctypes, "CDLL", return_value=libc), \
                 mock.patch.object(installer, "windows_noreplace_move") as move:
                with self.assertRaises(OSError) as raised:
                    installer.rename_noreplace(source, destination)
                self.assertEqual(raised.exception.errno, error)
                move.assert_not_called()

    def test_windows_fallback_encodes_escaped_same_drive_paths_and_uses_directory_move(self):
        source = Path("/mnt/c/Users/O'Neil/stage; keep")
        destination = Path("/mnt/c/Users/O'Neil/installed")
        calls = []

        def run(command, **_kwargs):
            calls.append(command)
            if command[:2] == ["wslpath", "-w"]:
                mapping = {
                    str(source): "C:\\Users\\O'Neil\\stage; keep\n",
                    str(destination): "C:\\Users\\O'Neil\\installed\n",
                }
                return type("Result", (), {"stdout": mapping[command[2]]})()
            if command[:2] == ["wslpath", "-u"]:
                return type("Result", (), {"stdout": "/mnt/c/Windows/System32/WindowsPowerShell/v1.0/powershell.exe\n"})()
            return type("Result", (), {"stdout": b"", "stderr": b""})()

        with mock.patch.object(installer.subprocess, "run", side_effect=run), \
             mock.patch.dict(installer.os.environ, {"WINDIR": "C:\\Windows"}), \
             mock.patch.object(Path, "is_file", return_value=True), \
             mock.patch.object(installer.os, "access", return_value=True):
            installer.windows_noreplace_move(source, destination)

        self.assertEqual(len(calls), 4)
        self.assertEqual(calls[2][:2], ["wslpath", "-u"])
        powershell_call = calls[-1]
        self.assertEqual(powershell_call[1:4], ["-NoLogo", "-NoProfile", "-NonInteractive"])
        self.assertEqual(powershell_call[4], "-EncodedCommand")
        script = base64.b64decode(powershell_call[5]).decode("utf-16le")
        self.assertIn("[System.IO.Directory]::Move(", script)
        self.assertIn("'C:\\Users\\O''Neil\\stage; keep'", script)
        self.assertIn("'C:\\Users\\O''Neil\\installed'", script)

    def test_windows_fallback_refuses_cross_drive_move_before_launching_powershell(self):
        source = Path("/mnt/c/stage")
        destination = Path("/mnt/d/installed")
        outputs = iter(("C:\\stage\n", "D:\\installed\n"))

        def run(_command, **_kwargs):
            return type("Result", (), {"stdout": next(outputs)})()

        with mock.patch.object(installer.subprocess, "run", side_effect=run), \
             mock.patch.dict(installer.os.environ, {"WINDIR": "C:\\Windows"}):
            with self.assertRaisesRegex(RuntimeError, "same drive"):
                installer.windows_noreplace_move(source, destination)

    def test_windows_directory_move_collision_is_refused_without_replacing_destination(self):
        source = Path("/mnt/c/route-stage")
        destination = Path("/mnt/c/route-installed")
        calls = []

        def run(command, **_kwargs):
            calls.append(command)
            if command[:2] == ["wslpath", "-w"]:
                value = "C:\\route-stage\n" if command[2] == str(source) else "C:\\route-installed\n"
                return type("Result", (), {"stdout": value})()
            if command[:2] == ["wslpath", "-u"]:
                return type("Result", (), {"stdout": "/mnt/c/Windows/System32/WindowsPowerShell/v1.0/powershell.exe\n"})()
            raise subprocess.CalledProcessError(1, command, stderr=b"destination already exists")

        with mock.patch.object(installer.subprocess, "run", side_effect=run), \
             mock.patch.dict(installer.os.environ, {"WINDIR": "C:\\Windows"}), \
             mock.patch.object(Path, "is_file", return_value=True), \
             mock.patch.object(installer.os, "access", return_value=True):
            with self.assertRaises(OSError) as raised:
                installer.windows_noreplace_move(source, destination)
        self.assertEqual(raised.exception.errno, errno.EIO)
        self.assertEqual(calls[-1][4], "-EncodedCommand")

    def test_windows_powershell_discovery_uses_the_system_root_not_path_lookup(self):
        result = type("Result", (), {"stdout": "/mnt/c/Windows/System32/WindowsPowerShell/v1.0/powershell.exe\n"})()
        with mock.patch.dict(installer.os.environ, {"WINDIR": "C:\\Windows"}), \
             mock.patch.object(installer.subprocess, "run", return_value=result) as run, \
             mock.patch.object(Path, "is_file", return_value=True), \
             mock.patch.object(installer.os, "access", return_value=True):
            executable = installer.find_windows_powershell("C:")
        self.assertEqual(executable, "/mnt/c/Windows/System32/WindowsPowerShell/v1.0/powershell.exe")
        self.assertEqual(run.call_args.args[0][:2], ["wslpath", "-u"])

    def test_windows_powershell_discovery_refuses_non_executable_system_binary(self):
        result = type("Result", (), {"stdout": "/mnt/c/Windows/System32/WindowsPowerShell/v1.0/powershell.exe\n"})()
        with mock.patch.dict(installer.os.environ, {"WINDIR": "C:\\Windows"}), \
             mock.patch.object(installer.subprocess, "run", return_value=result), \
             mock.patch.object(Path, "is_file", return_value=True), \
             mock.patch.object(installer.os, "access", return_value=False):
            with self.assertRaisesRegex(RuntimeError, "cannot execute"):
                installer.find_windows_powershell("C:")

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
