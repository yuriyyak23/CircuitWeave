import contextlib
import hashlib
import importlib.util
import io
import json
import os
from pathlib import Path
import subprocess
import sys
import stat
import shutil
import tempfile
import unittest
from unittest import mock


SCRIPT = Path(__file__).resolve().parents[2] / "tools/linux/publish-csharp-hls-generator-route-runtime.py"
SPEC = importlib.util.spec_from_file_location("route_runtime_publisher", SCRIPT)
publisher = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(publisher)

BUILD_TOOLCHAIN = {
    "schema": "circuitweave.csharp-hls-build-toolchain/v1", "sdkVersion": "11.0.100",
    "sdkTreeSha256": "8" * 64, "sdkFileCount": 15000, "sdkTotalBytes": 1200000000,
    "sdkArchiveSha512Expected": "1bec9cca2ec689b1e80245b84f2b53c9441d1aa6daccf2ceb27490768bffa95954fa585bd275def31069d874d543d9ba9e6591fe9ade2dbd9f34ec5c0fd0050c",
    "acquisitionManifestSha256Expected": "1180acf4ed473ee1356761872b0b0394ef6dc42084a457846bab79dffbc9c6ee",
    "globalJsonSha256": "9" * 64, "publishProfile": "release-linux-x64-self-contained-v1",
}


def write(path: Path, data: bytes):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(data)
    return {"path": path.name, "bytes": len(data), "sha256": hashlib.sha256(data).hexdigest()}


class RouteRuntimePublisherTests(unittest.TestCase):
    def make_synthetic_helper(self, root: Path):
        helper = root / "helper"
        source_path = "samples/HybridCPU/wsl-cgroup-dir.c"
        license_path = "LICENSE"
        source = b"synthetic pinned cgroup helper source\n"
        license_bytes = b"synthetic license\n"
        binary = b"synthetic static helper executable\n"
        source_sha, license_sha, binary_sha = map(
            lambda value: hashlib.sha256(value).hexdigest(), (source, license_bytes, binary))
        pin = {"schema": "circuitweave.csharp-hls-route-cgroup-helper-inputs/v1",
            "sourceRepository": "CircuitWeave-Studio", "sourceCommit": "d" * 40,
            "sourcePath": source_path, "sourceSha256": source_sha,
            "licensePath": license_path, "licenseSha256": license_sha,
            "binaryPath": "usr/bin/cw-cgroup-dir", "binaryBytes": len(binary),
            "binarySha256": binary_sha, "buildIdSha1": "e" * 40,
            "target": {"distribution": "Ubuntu", "release": "24.04", "architecture": "x86_64"},
            "toolchain": {}, "buildArguments": ["-static-pie", "-O2"]}
        pin_path = root / "helper-pin.json"
        pin_path.write_text(json.dumps(pin, separators=(",", ":")), encoding="utf-8")
        source_file = helper / "provenance/cw-cgroup-dir/source.c"
        license_file = helper / "provenance/cw-cgroup-dir/LICENSE"
        receipt_file = helper / "provenance/cw-cgroup-dir/build-receipt.v1.json"
        binary_file = helper / "usr/bin/cw-cgroup-dir"
        for path, data in ((source_file, source), (license_file, license_bytes), (binary_file, binary)):
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(data)
        os.chmod(binary_file, 0o755)
        helper_toolchain = {"testIdentity": "synthetic"}
        toolchain_sha = hashlib.sha256(publisher._CGROUP_HELPER_BUILD.canonical_json(helper_toolchain)).hexdigest()
        source_snapshot_sha = publisher._CGROUP_HELPER_BUILD.sha256(
            (publisher._CGROUP_HELPER_BUILD.SOURCE_SNAPSHOT_DOMAIN +
             (f"{license_path}\t{len(license_bytes)}\t{license_sha}\n"
              f"{source_path}\t{len(source)}\t{source_sha}\n").encode()))
        receipt = {"schema": publisher.CGROUP_HELPER_RECEIPT_SCHEMA,
            "sourceRepository": pin["sourceRepository"], "sourceCommit": pin["sourceCommit"],
            "sourcePath": source_path, "sourceSha256": source_sha,
            "sourceSnapshotSha256": source_snapshot_sha, "licensePath": license_path,
            "licenseSha256": license_sha, "target": pin["target"], "toolchain": helper_toolchain,
            "toolchainIdentitySha256": toolchain_sha, "buildArguments": pin["buildArguments"],
            "buildCommand": ["/usr/bin/gcc-13", "-static-pie", "-O2", "-o",
                "<output>/usr/bin/cw-cgroup-dir", "<source>/wsl-cgroup-dir.c"],
            "environment": {"PATH": "/usr/bin:/bin", "LC_ALL": "C", "LANG": "C"},
            "reproducibility": "two-clean-builds-byte-identical", "binaryPath": pin["binaryPath"],
            "binaryBytes": len(binary), "binarySha256": binary_sha, "binaryBuildIdSha1": pin["buildIdSha1"]}
        receipt_bytes = publisher._CGROUP_HELPER_BUILD.canonical_json(receipt)
        receipt_file.write_bytes(receipt_bytes)
        file_paths = ("provenance/cw-cgroup-dir/LICENSE", "provenance/cw-cgroup-dir/build-receipt.v1.json",
                      "provenance/cw-cgroup-dir/source.c", "usr/bin/cw-cgroup-dir")
        files = []
        for relative in file_paths:
            data = (helper / relative).read_bytes()
            files.append({"path": relative, "bytes": len(data), "sha256": hashlib.sha256(data).hexdigest()})
        files.sort(key=lambda row: row["path"].encode("utf-8"))
        lock = {"schema": publisher.CGROUP_HELPER_LOCK_SCHEMA, "component": "cw-cgroup-dir",
            "sourceRepository": pin["sourceRepository"], "sourceCommit": pin["sourceCommit"],
            "sourcePath": source_path, "sourceSha256": source_sha, "sourceSnapshotSha256": source_snapshot_sha,
            "licensePath": license_path, "licenseSha256": license_sha,
            "buildReceiptPath": "provenance/cw-cgroup-dir/build-receipt.v1.json",
            "buildReceiptSha256": hashlib.sha256(receipt_bytes).hexdigest(),
            "toolchainIdentitySha256": toolchain_sha, "binaryPath": pin["binaryPath"],
            "binaryBytes": len(binary), "binarySha256": binary_sha,
            "fileCount": len(files), "totalBytes": sum(row["bytes"] for row in files), "files": files}
        lock_path = helper / "csharp-hls-cgroup-helper-runtime-lock.v1.json"
        lock_bytes = publisher._CGROUP_HELPER_BUILD.canonical_json(lock)
        lock_path.write_bytes(lock_bytes)
        return helper, pin_path, hashlib.sha256(lock_bytes).hexdigest(), {
            "provenance/cw-cgroup-dir/source.c": source,
            "provenance/cw-cgroup-dir/build-receipt.v1.json": receipt_bytes,
            "usr/bin/cw-cgroup-dir": binary,
            "csharp-hls-cgroup-helper-runtime-lock.v1.json": lock_bytes,
        }

    def test_v9_composes_verified_helper_and_refuses_helper_artifact_mutations(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            helper, helper_pin, helper_lock_sha, mutable_helper_files = self.make_synthetic_helper(root)
            self.assertEqual("d" * 40, json.loads(helper_pin.read_text())["sourceCommit"])
            core, capture, system, python, acquired = [root / name for name in
                ("core", "capture", "system", "python", "acquired")]
            core.mkdir(); capture.mkdir(); system.mkdir(); acquired.mkdir()
            core_paths = sorted(publisher.REQUIRED - publisher.SYSTEM_RUNTIME_PATHS - {"capture/dotnet/dotnet"})
            core_rows = []
            for relative in core_paths:
                data = relative.encode()
                source = core / relative.removeprefix("core/")
                source.parent.mkdir(parents=True, exist_ok=True); source.write_bytes(data)
                core_rows.append((relative.removeprefix("core/"), source, len(data), hashlib.sha256(data).hexdigest(), False))
            capture_rows = []
            for relative in ("dotnet", "sdk/11.0.100/MSBuild.dll"):
                data = relative.encode(); source = capture / relative
                source.parent.mkdir(parents=True, exist_ok=True); source.write_bytes(data)
                capture_rows.append((relative, source, len(data), hashlib.sha256(data).hexdigest(), relative == "dotnet"))
            system_rows = []
            for relative in sorted(publisher.SYSTEM_RUNTIME_PATHS - {"usr/bin/python3", "usr/bin/cw-cgroup-dir"}):
                data = relative.encode(); source = system / relative
                source.parent.mkdir(parents=True, exist_ok=True); source.write_bytes(data)
                system_rows.append((relative, source, len(data), hashlib.sha256(data).hexdigest(), False))
            python_rows = []
            for relative in ("usr/bin/python3", "usr/lib/python3.14/os.py"):
                data = relative.encode(); source = python / relative
                source.parent.mkdir(parents=True, exist_ok=True); source.write_bytes(data)
                python_rows.append((relative, source, len(data), hashlib.sha256(data).hexdigest(), relative.endswith("python3")))
            core_lock, capture_lock, system_lock = root / "core-lock.json", root / "capture-lock.json", root / "system-lock.json"
            core_lock.write_text(json.dumps({"schema": "circuitweave.csharp-hls-runtime-lock/v4"}), encoding="utf-8")
            capture_lock.write_text("{}", encoding="utf-8"); system_lock.write_text("[]", encoding="utf-8")
            core_lock_sha, capture_lock_sha, system_lock_sha = (hashlib.sha256(path.read_bytes()).hexdigest()
                for path in (core_lock, capture_lock, system_lock))
            capture_binding = {"lockSha256": capture_lock_sha, "receiptSha256": "1" * 64,
                "manifestSha256": "2" * 64, "treeSha256": "3" * 64,
                "fileCount": len(capture_rows), "totalBytes": sum(row[2] for row in capture_rows)}
            core_doc = {"schema": "circuitweave.csharp-hls-runtime-lock/v4", "sourceHead": "a" * 40,
                "sourceSnapshotSha256": "b" * 64, "buildToolchain": {"captureAcquisition": capture_binding}}
            capture_doc = {"acquisition": {"receiptSha256": "1" * 64, "manifestSha256": "2" * 64,
                "treeSha256": "3" * 64}, "sdkVersion": "11.0.100",
                "fileCount": len(capture_rows), "totalBytes": sum(row[2] for row in capture_rows)}
            manifest_path, source_evidence, receipt_path = root / "system-inputs.json", root / "source-evidence.tar.gz", acquired / publisher._ACQUIRER.RECEIPT_FILENAME
            manifest_bytes, evidence_bytes, receipt_bytes = b"{}\n", b"verified source evidence\n", b"synthetic acquisition receipt\n"
            manifest_path.write_bytes(manifest_bytes); source_evidence.write_bytes(evidence_bytes); receipt_path.write_bytes(receipt_bytes)
            manifest = {"distribution": "ubuntu", "release": "24.04", "architecture": "amd64"}
            receipt = {"treeSha256": "3" * 64, "sourceEvidenceSha256": hashlib.sha256(evidence_bytes).hexdigest(),
                "sourceSnapshotSha256": "4" * 64, "repositorySignerFingerprint": "5" * 40}
            system_doc = []
            python_root_rows = python_rows
            output_dir = root / "bundle"
            args = ["--core-runtime", str(core), "--core-lock", str(core_lock),
                "--capture-runtime", str(capture), "--capture-lock", str(capture_lock),
                "--system-runtime", str(system), "--system-lock", str(system_lock),
                "--python-runtime", str(python), "--system-acquisition-manifest", str(manifest_path),
                "--system-acquired-runtime", str(acquired), "--system-source-evidence", str(source_evidence),
                "--cgroup-helper-runtime", str(helper), "--cgroup-helper-lock-sha256", helper_lock_sha,
                "--bundle-dir", str(output_dir), "--staging-parent", str(root)]
            def invoke(name):
                command = args.copy(); command[command.index("--bundle-dir") + 1] = str(root / name)
                stderr = io.StringIO(); stdout = io.StringIO()
                component_side_effect = lambda _root, _lock, kind, **_kwargs: (
                    (core_rows, "b" * 64, core_lock_sha, core_doc) if kind == "core" else
                    (capture_rows, None, capture_lock_sha, capture_doc) if kind == "capture" else
                    (system_rows, None, system_lock_sha, system_doc))
                original_stat = Path.stat
                def stat_with_executable(path, *stat_args, **stat_kwargs):
                    observed = original_stat(path, *stat_args, **stat_kwargs)
                    if path == helper / "usr/bin/cw-cgroup-dir":
                        return os.stat_result((observed.st_mode | 0o111, *observed[1:]))
                    return observed
                with mock.patch.object(publisher, "CGROUP_HELPER_PIN_PATH", helper_pin), \
                     mock.patch.object(Path, "stat", autospec=True, side_effect=stat_with_executable), \
                     mock.patch.object(publisher, "component_rows", side_effect=component_side_effect), \
                     mock.patch.object(publisher, "verify_core_capture_binding"), \
                     mock.patch.object(publisher, "producer_image_sha256", return_value="6" * 64), \
                     mock.patch.object(publisher, "python_rows", return_value=python_root_rows), \
                     mock.patch.object(publisher, "verify_python_route_mode_policy"), \
                     mock.patch.object(publisher, "verify_python_package_coverage"), \
                     mock.patch.object(publisher, "verify_system_acquisition",
                         return_value=(manifest, receipt, manifest_bytes, receipt_bytes)), \
                     mock.patch.object(sys, "argv", [str(SCRIPT), *command]), \
                     contextlib.redirect_stderr(stderr), contextlib.redirect_stdout(stdout):
                    result = publisher.main()
                return result, stdout.getvalue(), stderr.getvalue(), root / name
            result, output, error, bundle = invoke("bundle")
            self.assertEqual(0, result, error)
            route_lock = json.loads((bundle / "csharp-hls-generator-route-runtime-lock.json").read_text())
            self.assertEqual(publisher.SCHEMA_V9, route_lock["schema"])
            self.assertEqual(publisher.PATH_ENCODING, route_lock["pathEncoding"])
            component = route_lock["components"]["cgroupHelper"]
            self.assertEqual(helper_lock_sha, component["lockSha256"])
            self.assertEqual(publisher.CGROUP_HELPER_LOCK_PATH, component["lockPath"])
            self.assertEqual(13, len(component))
            routes = {row["path"]: row for row in route_lock["files"]}
            self.assertIn("usr/bin/cw-cgroup-dir", routes)
            runtime = bundle / "runtime"
            self.assertEqual(mutable_helper_files["csharp-hls-cgroup-helper-runtime-lock.v1.json"],
                (runtime / publisher.CGROUP_HELPER_LOCK_PATH).read_bytes())
            self.assertNotIn("usr/bin/cw-cgroup-dir", {row[0] for row in system_rows})

            helper_relative_mutations = [
                ("lock", helper / "csharp-hls-cgroup-helper-runtime-lock.v1.json", b"tampered lock\n",
                 "external SHA pin"),
                ("source", helper / "provenance/cw-cgroup-dir/source.c", b"tampered source\n",
                 "differs from its lock row"),
                ("receipt", helper / "provenance/cw-cgroup-dir/build-receipt.v1.json", b"tampered receipt\n",
                 "differs from its lock row"),
                ("binary", helper / "usr/bin/cw-cgroup-dir", b"tampered binary\n",
                 "differs from its lock row")]
            original = {path: path.read_bytes() for _, path, _, _ in helper_relative_mutations}
            for name, path, changed, expected in helper_relative_mutations:
                path.write_bytes(b"Z" * len(original[path]))
                if path.name == "cw-cgroup-dir": os.chmod(path, 0o755)
                refused, _out, stderr, _bundle = invoke("refused-" + name)
                self.assertEqual(2, refused, name + ": " + stderr)
                self.assertIn(expected, stderr, name + ": " + stderr)
                path.write_bytes(original[path])
                if path.name == "cw-cgroup-dir": os.chmod(path, 0o755)

    def test_cgroup_helper_verifier_delegates_to_builder_verification(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            binary = root / "usr/bin/cw-cgroup-dir"
            binary.parent.mkdir(parents=True); binary.write_bytes(b"binary")
            lock_path = root / publisher.CGROUP_HELPER_LOCK_NAME
            lock_path.write_bytes(b"lock")
            lock = {"sourceCommit": "d" * 40, "sourceSnapshotSha256": "a" * 64,
                "sourceSha256": "b" * 64, "licenseSha256": "c" * 64,
                "buildReceiptSha256": "e" * 64, "toolchainIdentitySha256": "f" * 64,
                "binaryPath": "usr/bin/cw-cgroup-dir", "binarySha256": "1" * 64,
                "binaryBytes": 6, "fileCount": 4, "totalBytes": 100}
            rows = [{"path": "usr/bin/cw-cgroup-dir", "bytes": 6, "sha256": "1" * 64}]
            with mock.patch.object(publisher._CGROUP_HELPER_BUILD, "verify_bundle",
                                   return_value=(lock, rows)) as verify:
                component, mapped = publisher.verify_cgroup_helper_bundle(root, "2" * 64)
                verify.assert_called_once_with(root, "2" *  64, publisher.CGROUP_HELPER_PIN_PATH)
            self.assertEqual("d" * 40, component["sourceCommit"])
            self.assertEqual(["usr/bin/cw-cgroup-dir", publisher.CGROUP_HELPER_LOCK_PATH],
                [row[0] for row in mapped])

    def test_cgroup_helper_lock_sha_argument_requires_runtime_together(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            arguments = ["--core-runtime", str(root / "core"), "--core-lock", str(root / "core-lock.json"),
                "--capture-runtime", str(root / "capture"), "--capture-lock", str(root / "capture-lock.json"),
                "--system-runtime", str(root / "system"), "--system-lock", str(root / "system-lock.json"),
                "--python-runtime", str(root / "python"), "--bundle-dir", str(root / "bundle"),
                "--cgroup-helper-lock-sha256", "a" * 64]
            stderr = io.StringIO()
            with mock.patch.object(sys, "argv", [str(SCRIPT), *arguments]), contextlib.redirect_stderr(stderr):
                self.assertEqual(2, publisher.main())
            self.assertIn("--cgroup-helper-runtime and --cgroup-helper-lock-sha256 must be supplied together",
                          stderr.getvalue())

    def test_v4_rejects_symlink_system_lock_and_manifest_inputs(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            system_lock, manifest = root / "system-lock.json", root / "inputs.json"
            arguments = ["--core-runtime", str(root / "core"), "--core-lock", str(root / "core-lock.json"),
                "--capture-runtime", str(root / "capture"), "--capture-lock", str(root / "capture-lock.json"),
                "--system-runtime", str(root / "system"), "--system-lock", str(system_lock),
                "--python-runtime", str(root / "python"), "--system-acquisition-manifest", str(manifest),
                "--system-acquired-runtime", str(root / "acquired"), "--bundle-dir", str(root / "bundle")]
            for target, expected in ((system_lock, "system lock input must not be a symlink"),
                                     (manifest, "acquisition manifest must not be a symlink")):
                stderr = io.StringIO()
                with mock.patch.object(Path, "is_symlink", autospec=True,
                                      side_effect=lambda path, selected=target: path == selected), \
                        mock.patch.object(sys, "argv", [str(SCRIPT), *arguments]), \
                        contextlib.redirect_stderr(stderr):
                    result = publisher.main()
                self.assertEqual(result, 2)
                self.assertIn(expected, stderr.getvalue())

    def test_component_rows_returns_full_multifile_locked_closure(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            payloads = {"CircuitWeave.Cli": b"apphost", "CircuitWeave.Cli.dll": b"managed-entry"}
            rows = []
            for name, data in payloads.items():
                (root / name).write_bytes(data)
                rows.append({"path": name, "bytes": len(data), "sha256": hashlib.sha256(data).hexdigest()})
            rows.sort(key=lambda row: row["path"].encode("utf-8"))
            lock = root / "core-lock.json"
            lock.write_text(json.dumps({
                "schema": "circuitweave.csharp-hls-runtime-lock/v2", "rid": "linux-x64",
                "selfContained": True, "sourceHead": "a" * 40, "sourceSnapshotSha256": "b" * 64,
                "buildToolchain": BUILD_TOOLCHAIN,
                "fileCount": len(rows), "totalBytes": sum(row["bytes"] for row in rows), "files": rows,
            }), encoding="utf-8")

            mapped, identity, lock_sha, doc = publisher.component_rows(root, lock, "core")

            self.assertEqual([row[0] for row in mapped], [row["path"] for row in rows])
            self.assertEqual(len(mapped), 2)
            self.assertEqual(identity, "b" * 64)
            self.assertEqual(doc["sourceHead"], "a" * 40)
            self.assertEqual(lock_sha, hashlib.sha256(lock.read_bytes()).hexdigest())
            doc["buildToolchain"] = {**BUILD_TOOLCHAIN, "sdkArchiveSha512Expected": "0" * 128}
            lock.write_text(json.dumps(doc), encoding="utf-8")
            with self.assertRaisesRegex(ValueError, "build-toolchain metadata"):
                publisher.component_rows(root, lock, "core")

    def test_core_v4_recomputes_and_requires_producer_image_digest(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            payloads = {"CircuitWeave.Cli": b"apphost", "CircuitWeave.Cli.dll": b"managed-entry"}
            rows = []
            for name, data in payloads.items():
                (root / name).write_bytes(data)
                rows.append({"path": name, "bytes": len(data), "sha256": hashlib.sha256(data).hexdigest()})
            rows.sort(key=lambda row: row["path"].encode("utf-8"))
            mapped = [(row["path"], root / row["path"], row["bytes"], row["sha256"], False) for row in rows]
            snapshot = "b" * 64
            image = publisher.producer_image_sha256(mapped, snapshot)
            toolchain = {**BUILD_TOOLCHAIN, "schema": "circuitweave.csharp-hls-build-toolchain/v2",
                "captureAcquisition": {"lockSha256": "1" * 64, "receiptSha256": "2" * 64,
                    "manifestSha256": "3" * 64, "treeSha256": "4" * 64,
                    "fileCount": 1, "totalBytes": 1}}
            doc = {"schema": "circuitweave.csharp-hls-runtime-lock/v4", "rid": "linux-x64",
                "selfContained": True, "sourceHead": "a" * 40, "sourceSnapshotSha256": snapshot,
                "producerImageSha256": image, "buildToolchain": toolchain,
                "fileCount": len(rows), "totalBytes": sum(row["bytes"] for row in rows), "files": rows}
            lock = root / "core-lock-v4.json"
            lock.write_text(json.dumps(doc), encoding="utf-8")
            verified, identity, _, _ = publisher.component_rows(root, lock, "core")
            self.assertEqual(identity, snapshot)
            self.assertEqual(image, publisher.producer_image_sha256(verified, snapshot))

            for field, value in (("producerImageSha256", "0" * 64), ("producerImageSha256", None)):
                mutated = json.loads(json.dumps(doc))
                if value is None:
                    mutated.pop(field)
                else:
                    mutated[field] = value
                lock.write_text(json.dumps(mutated), encoding="utf-8")
                with self.assertRaisesRegex(ValueError, "producer image SHA-256"):
                    publisher.component_rows(root, lock, "core")

    def test_core_v3_capture_binding_cross_links_lock_receipt_tree_and_sdk(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            payloads = {"dotnet": b"capture-host", "sdk/11.0.100/MSBuild.dll": b"sdk-msbuild"}
            capture_rows = []
            for relative, data in payloads.items():
                path = root.joinpath(*relative.split("/"))
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(data)
                capture_rows.append((relative, path, len(data), hashlib.sha256(data).hexdigest(), relative == "dotnet"))
            tree_rows = [{"path": relative, "bytes": size, "sha256": digest, "executable": executable}
                         for relative, _path, size, digest, executable in capture_rows]
            tree_rows.sort(key=lambda row: row["path"].encode())
            tree_sha = hashlib.sha256(json.dumps(tree_rows, separators=(",", ":")).encode()).hexdigest()
            sdk_rows = [{"path": relative.removeprefix("sdk/11.0.100/"), "kind": "file", "bytes": size,
                         "sha256": digest, "executable": executable}
                        for relative, _path, size, digest, executable in capture_rows
                        if relative.startswith("sdk/11.0.100/")]
            sdk_sha = hashlib.sha256(b"circuitweave-csharp-hls-sdk-tree/v1\n" +
                json.dumps(sdk_rows, separators=(",", ":")).encode()).hexdigest()
            lock_sha, receipt_sha, manifest_sha = "a" * 64, "b" * 64, "c" * 64
            capture = {"fileCount": len(capture_rows), "totalBytes": sum(row[2] for row in capture_rows),
                "acquisition": {"receiptSha256": receipt_sha, "manifestSha256": manifest_sha,
                                "treeSha256": tree_sha, "fileCount": len(capture_rows),
                                "totalBytes": sum(row[2] for row in capture_rows)}}
            toolchain = {**BUILD_TOOLCHAIN, "schema": "circuitweave.csharp-hls-build-toolchain/v2",
                "sdkTreeSha256": sdk_sha, "sdkFileCount": len(sdk_rows),
                "sdkTotalBytes": sum(row["bytes"] for row in sdk_rows),
                "captureAcquisition": {"lockSha256": lock_sha, "receiptSha256": receipt_sha,
                    "manifestSha256": manifest_sha, "treeSha256": tree_sha,
                    "fileCount": capture["fileCount"], "totalBytes": capture["totalBytes"]}}
            core = {"schema": "circuitweave.csharp-hls-runtime-lock/v3", "buildToolchain": toolchain}
            publisher.verify_core_capture_binding(core, capture, lock_sha, capture_rows)
            for field, value, expected in (
                    ("lockSha256", "0" * 64, "capture-acquisition binding"),
                    ("receiptSha256", "0" * 64, "capture-acquisition binding"),
                    ("manifestSha256", "0" * 64, "capture-acquisition binding"),
                    ("treeSha256", "0" * 64, "capture-acquisition binding"),
                    ("fileCount", capture["fileCount"] + 1, "capture-acquisition binding"),
                    ("totalBytes", capture["totalBytes"] + 1, "capture-acquisition binding")):
                mutated = json.loads(json.dumps(core))
                mutated["buildToolchain"]["captureAcquisition"][field] = value
                with self.assertRaisesRegex(ValueError, expected):
                    publisher.verify_core_capture_binding(mutated, capture, lock_sha, capture_rows)
            mutated = json.loads(json.dumps(core))
            mutated["buildToolchain"]["sdkTreeSha256"] = "0" * 64
            with self.assertRaisesRegex(ValueError, "SDK subtree"):
                publisher.verify_core_capture_binding(mutated, capture, lock_sha, capture_rows)
            with self.assertRaisesRegex(ValueError, "capture runtime rows"):
                publisher.verify_core_capture_binding(core, capture, lock_sha, capture_rows[:-1])

    def test_v7_system_lock_decodes_only_for_source_and_materialized_path(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            raw = "usr/lib/systemd/system/system-systemd\\x2dmute@0[Å]%name.slice"
            source = root.joinpath(*raw.split("/"))
            source.parent.mkdir(parents=True)
            payload = b"retained posix file"
            source.write_bytes(payload)
            encoded = publisher.encode_portable_posix_path(raw)
            lock = root / "system-lock.json"
            lock.write_text(json.dumps([{"path": encoded, "length": len(payload),
                                         "sha256": hashlib.sha256(payload).hexdigest()}]), encoding="utf-8")

            mapped, _, _, _ = publisher.component_rows(root, lock, "system",
                                                       path_encoding=publisher.PATH_ENCODING)
            self.assertEqual(encoded, mapped[0][0])
            self.assertEqual(source, mapped[0][1])
            stage = root / "staged"
            stage.mkdir()
            with mock.patch.object(publisher, "REQUIRED", set()):
                entries, total = publisher.copy_locked(stage, mapped, path_encoding=publisher.PATH_ENCODING)
            self.assertEqual(len(payload), total)
            self.assertEqual(encoded, next(iter(entries.values()))["path"])
            self.assertEqual(payload, stage.joinpath(*raw.split("/")).read_bytes())

    def test_portable_posix_path_codec_is_canonical_and_reversible(self):
        raw = "usr/lib/systemd/system/system-systemd\\x2dmute@0[Å]%name.slice"
        encoded = "usr/lib/systemd/system/system-systemd%5Cx2dmute%400%5B%C3%85%5D%25name.slice"
        self.assertEqual(encoded, publisher.encode_portable_posix_path(raw))
        self.assertEqual(raw, publisher.decode_portable_posix_path(encoded))
        for invalid in ("usr/bin/%", "usr/bin/%2f", "usr/bin/%2F", "usr/bin/%00",
                        "usr/bin/%41", "usr//bin/demo", "usr/../bin/demo", "usr/bin/raw@name"):
            with self.subTest(invalid=invalid), self.assertRaises(ValueError):
                publisher.decode_portable_posix_path(invalid)

    def test_composes_locked_components_with_exact_paths_and_exec_flags(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            core, capture, system, python = [root / name for name in ("core", "capture", "system", "python")]
            core_rows = []
            core_required = publisher.REQUIRED - publisher.SYSTEM_RUNTIME_PATHS - {"capture/dotnet/dotnet"}
            for relative in sorted(core_required):
                path = core / relative.removeprefix("core/")
                data = relative.encode()
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(data)
                core_rows.append({"path": path.relative_to(core).as_posix(), "bytes": len(data),
                                  "sha256": hashlib.sha256(data).hexdigest()})
            core_doc = {"schema": "circuitweave.csharp-hls-runtime-lock/v2", "rid": "linux-x64",
                        "selfContained": True, "sourceHead": "1" * 40, "sourceSnapshotSha256": "a" * 64,
                        "buildToolchain": BUILD_TOOLCHAIN,
                        "fileCount": len(core_rows), "totalBytes": sum(row["bytes"] for row in core_rows),
                        "files": core_rows}
            core_lock = root / "core-lock.json"
            core_lock.write_text(json.dumps(core_doc), encoding="utf-8")

            capture_rows = []
            capture_names = ["dotnet", "sdk/11.0.100/MSBuild.dll"]
            for relative in capture_names:
                path = capture / relative
                data = relative.encode()
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(data)
                capture_rows.append({"path": relative, "bytes": len(data),
                                     "sha256": hashlib.sha256(data).hexdigest(), "executable": relative == "dotnet"})
            capture_doc = {"schema": "circuitweave.csharp-hls-capture-runtime-lock/v3", "rid": "linux-x64",
                           "sdkVersion": "11.0.100",
                           "acquisition": {"schema": "circuitweave.csharp-hls-capture-runtime-acquisition/v2",
                                           "receiptSha256": "2" * 64, "manifestSha256": "3" * 64,
                                           "treeSha256": "4" * 64},
                           "fileCount": len(capture_rows),
                           "totalBytes": sum(row["bytes"] for row in capture_rows), "files": capture_rows}
            capture_lock = root / "capture-lock.json"
            capture_lock.write_text(json.dumps(capture_doc), encoding="utf-8")

            system_rows = []
            system_names = sorted(publisher.SYSTEM_RUNTIME_PATHS - {"usr/bin/python3"})
            for relative in sorted(set(system_names)):
                path = system / relative
                data = relative.encode()
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(data)
                system_rows.append({"path": relative, "length": len(data),
                                    "sha256": hashlib.sha256(data).hexdigest()})
            system_lock = root / "system-lock.json"
            system_lock.write_text(json.dumps(system_rows), encoding="utf-8")

            for relative in ("usr/bin/python3", "usr/lib/python3.14/os.py"):
                path = python / relative
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(relative.encode())

            mapped = [("core/" + row["path"], core / row["path"], row["bytes"], row["sha256"], False)
                      for row in core_rows]
            mapped += [("capture/dotnet/" + row["path"], capture / row["path"], row["bytes"], row["sha256"], row["executable"])
                       for row in capture_rows]
            mapped += [(row["path"], system / row["path"], row["length"], row["sha256"], False)
                       for row in system_rows]
            mapped += publisher.python_rows(python)
            stage = root / "stage"
            stage.mkdir()
            files, _ = publisher.copy_locked(stage, mapped)
            self.assertEqual(set(files), publisher.REQUIRED |
                             {"capture/dotnet/sdk/11.0.100/MSBuild.dll", "usr/lib/python3.14/os.py"})
            self.assertTrue(files["usr/bin/python3"]["executable"])
            self.assertTrue(files["capture/dotnet/dotnet"]["executable"])
            self.assertTrue(files["core/CircuitWeave.Cli"]["executable"])
            self.assertTrue(files["core/tools/linux/run-csharp-hls-generator-observe.py"]["executable"])
            self.assertFalse(files["core/tools/linux/run-csharp-hls-generator-route.py"]["executable"])

    def test_route_producer_image_identity_matches_studio_contract(self):
        rows = [("CircuitWeave.Cli", Path("apphost"), 7, hashlib.sha256(b"apphost").hexdigest(), False),
                ("CircuitWeave.Cli.dll", Path("managed"), 7, hashlib.sha256(b"managed").hexdigest(), False)]
        inventory = "\n".join(row[0] + "\t" + str(row[2]) + "\t" + row[3] for row in rows)
        expected = hashlib.sha256(("circuitweave-csharp-hls-producer-image/v1\n" + "A" * 64 +
                                   "\n" + inventory + "\n").encode()).hexdigest()
        self.assertEqual(publisher.producer_image_sha256(rows, "a" * 64), expected)

    def test_system_acquisition_v2_validates_explicit_dangling_man_omissions(self):
        def run_case(mutate=None, add_target=False):
            with tempfile.TemporaryDirectory() as temporary:
                root = Path(temporary)
                acquired = root / "acquired"
                acquired.mkdir()
                archive_hash = "f" * 64
                package = {"name": "manpages", "version": "1.0-1", "architecture": "amd64",
                           "fileName": "manpages_1.0-1_amd64.deb", "url": "https://example.invalid/manpages.deb",
                           "sha256": archive_hash}
                manifest = {"schema": publisher._ACQUIRER.MANIFEST_SCHEMA, "distribution": "ubuntu",
                            "release": "24.04", "architecture": "amd64", "packages": [package]}
                manifest_path = root / "inputs.json"
                manifest_bytes = json.dumps(manifest, separators=(",", ":")).encode()
                manifest_path.write_bytes(manifest_bytes)
                body = b"tool"
                tool = acquired / "usr/bin/demo"
                tool.parent.mkdir(parents=True)
                tool.write_bytes(body)
                rows = [{"path": "usr/bin/demo", "bytes": len(body),
                         "sha256": hashlib.sha256(body).hexdigest(), "executable": False}]
                canonical_rows = json.dumps(rows, ensure_ascii=False, separators=(",", ":")).encode()
                omission = {"path": "usr/share/man/man1/demo.1", "target": "../man7/demo.7",
                            "package": {"name": "manpages", "version": "1.0-1", "architecture": "amd64",
                                        "fileName": "manpages_1.0-1_amd64.deb", "archiveSha256": archive_hash}}
                receipt = {"schema": publisher._ACQUIRER.RECEIPT_SCHEMA_V2,
                           "manifestSha256": hashlib.sha256(manifest_bytes).hexdigest(),
                           "distribution": "ubuntu", "release": "24.04", "architecture": "amd64",
                           "dpkgDebVersion": "dpkg-deb test", "treeSha256": hashlib.sha256(canonical_rows).hexdigest(),
                           "fileCount": 1, "totalBytes": len(body), "packages": [{
                               "name": "manpages", "version": "1.0-1", "architecture": "amd64",
                               "fileName": "manpages_1.0-1_amd64.deb", "archiveSha256": archive_hash,
                               "fileCount": 1, "expandedBytes": len(body)}],
                           "omittedDanglingManSymlinkCount": 1,
                           "omittedDanglingManSymlinks": [omission]}
                if mutate:
                    mutate(receipt)
                receipt_bytes = (json.dumps(receipt, separators=(",", ":")) + "\n").encode()
                (acquired / publisher._ACQUIRER.RECEIPT_FILENAME).write_bytes(receipt_bytes)
                if add_target:
                    target = acquired / "usr/share/man/man7/demo.7"
                    target.parent.mkdir(parents=True)
                    target.write_bytes(b"now-present")
                return publisher.verify_system_acquisition(manifest_path, acquired)

        manifest, receipt, _, _ = run_case()
        self.assertEqual(publisher._ACQUIRER.RECEIPT_SCHEMA_V2, receipt["schema"])
        self.assertEqual(1, receipt["omittedDanglingManSymlinkCount"])
        with self.assertRaisesRegex(ValueError, "reason does not match"):
            run_case(lambda receipt: receipt["omittedDanglingManSymlinks"][0].update(path="usr/bin/nope"))
        with self.assertRaisesRegex(ValueError, "not bound to a manifest package"):
            run_case(lambda receipt: receipt["omittedDanglingManSymlinks"][0]["package"].update(archiveSha256="0" * 64))
        with self.assertRaisesRegex(ValueError, "list/count"):
            run_case(lambda receipt: receipt.update(omittedDanglingManSymlinkCount=2))
        with self.assertRaisesRegex(ValueError, "present file"):
            run_case(add_target=True)

    def test_system_acquisition_v3_accepts_only_bound_doc_directory_aliases(self):
        def run_case(mutate=None, target_kind="directory"):
            with tempfile.TemporaryDirectory() as temporary:
                root = Path(temporary)
                acquired = root / "acquired"
                acquired.mkdir()
                archive_hash = "f" * 64
                packages = [
                    {"name": "libgcc-s1", "version": "16.1", "architecture": "amd64",
                     "fileName": "libgcc-s1.deb", "url": "https://example.invalid/libgcc.deb", "sha256": archive_hash},
                    {"name": "gcc-16-base", "version": "16.1", "architecture": "amd64",
                     "fileName": "gcc-16-base.deb", "url": "https://example.invalid/gcc-base.deb", "sha256": "e" * 64},
                ]
                manifest = {"schema": publisher._ACQUIRER.MANIFEST_SCHEMA, "distribution": "ubuntu",
                            "release": "24.04", "architecture": "amd64", "packages": packages}
                manifest_path = root / "inputs.json"
                manifest_bytes = json.dumps(manifest, separators=(",", ":")).encode()
                manifest_path.write_bytes(manifest_bytes)
                doc = acquired / "usr/share/doc/gcc-16-base"
                doc.mkdir(parents=True)
                body = b"copyright"
                (doc / "copyright").write_bytes(body)
                if target_kind == "file":
                    shutil.rmtree(doc)
                    doc.write_bytes(b"not-a-directory")
                elif target_kind == "absent":
                    shutil.rmtree(doc)
                row = {"path": "usr/share/doc/gcc-16-base/copyright", "bytes": len(body),
                       "sha256": hashlib.sha256(body).hexdigest(), "executable": False}
                rows = [row] if target_kind == "directory" else []
                tree_sha = hashlib.sha256(json.dumps(rows, ensure_ascii=False, separators=(",", ":")).encode()).hexdigest()
                omission = {"path": "usr/share/doc/libgcc-s1", "target": "/usr/share/doc/gcc-16-base",
                            "reason": "directory-alias",
                            "package": {"name": "libgcc-s1", "version": "16.1", "architecture": "amd64",
                                        "fileName": "libgcc-s1.deb", "archiveSha256": archive_hash}}
                receipt = {"schema": publisher._ACQUIRER.RECEIPT_SCHEMA_V3,
                           "manifestSha256": hashlib.sha256(manifest_bytes).hexdigest(),
                           "distribution": "ubuntu", "release": "24.04", "architecture": "amd64",
                           "dpkgDebVersion": "dpkg-deb test", "treeSha256": tree_sha,
                           "fileCount": len(rows), "totalBytes": sum(r["bytes"] for r in rows),
                           "packages": [
                               {"name": "libgcc-s1", "version": "16.1", "architecture": "amd64",
                                "fileName": "libgcc-s1.deb", "archiveSha256": archive_hash,
                                "fileCount": 0, "expandedBytes": 0},
                               {"name": "gcc-16-base", "version": "16.1", "architecture": "amd64",
                                "fileName": "gcc-16-base.deb", "archiveSha256": "e" * 64,
                                "fileCount": len(rows), "expandedBytes": sum(r["bytes"] for r in rows)}],
                           "omittedSymlinkCount": 1, "omittedSymlinks": [omission]}
                if mutate:
                    mutate(receipt)
                (acquired / publisher._ACQUIRER.RECEIPT_FILENAME).write_text(
                    json.dumps(receipt, separators=(",", ":")) + "\n", encoding="utf-8")
                return publisher.verify_system_acquisition(manifest_path, acquired)

        _, receipt, _, _ = run_case()
        self.assertEqual(publisher._ACQUIRER.RECEIPT_SCHEMA_V3, receipt["schema"])
        self.assertEqual("directory-alias", receipt["omittedSymlinks"][0]["reason"])
        with self.assertRaisesRegex(ValueError, "reason does not match"):
            run_case(lambda receipt: receipt["omittedSymlinks"][0].update(reason="directory-alias", path="usr/share/man/a"))
        with self.assertRaisesRegex(ValueError, "does not resolve to an in-tree directory"):
            run_case(target_kind="absent")
        with self.assertRaisesRegex(ValueError, "resolves to a present file"):
            run_case(target_kind="file")

    def test_system_acquisition_v4_accepts_only_exact_systemd_modules_alias(self):
        def run_case(mutate=None, add_target=False):
            with tempfile.TemporaryDirectory() as temporary:
                root = Path(temporary)
                acquired = root / "acquired"
                acquired.mkdir()
                package = {"name": "systemd", "version": "257.5-1", "architecture": "amd64",
                           "fileName": "systemd_257.5-1_amd64.deb", "url": "https://example.invalid/systemd.deb",
                           "sha256": "f" * 64}
                manifest = {"schema": publisher._ACQUIRER.MANIFEST_SCHEMA, "distribution": "ubuntu",
                            "release": "24.04", "architecture": "amd64", "packages": [package]}
                manifest_path = root / "inputs.json"
                manifest_bytes = json.dumps(manifest, separators=(",", ":")).encode()
                manifest_path.write_bytes(manifest_bytes)
                payload = b"tool"
                tool = acquired / "usr/bin/demo"
                tool.parent.mkdir(parents=True)
                tool.write_bytes(payload)
                rows = [{"path": "usr/bin/demo", "bytes": len(payload),
                         "sha256": hashlib.sha256(payload).hexdigest(), "executable": False}]
                omission = {"path": "etc/modules-load.d/modules.conf", "target": "../modules",
                            "reason": "unowned-system-config-alias",
                            "package": {"name": "systemd", "version": "257.5-1", "architecture": "amd64",
                                        "fileName": "systemd_257.5-1_amd64.deb", "archiveSha256": "f" * 64}}
                receipt = {"schema": publisher._ACQUIRER.RECEIPT_SCHEMA_V4,
                           "manifestSha256": hashlib.sha256(manifest_bytes).hexdigest(),
                           "distribution": "ubuntu", "release": "24.04", "architecture": "amd64",
                           "dpkgDebVersion": "dpkg-deb test",
                           "treeSha256": hashlib.sha256(json.dumps(rows, separators=(",", ":")).encode()).hexdigest(),
                           "fileCount": 1, "totalBytes": len(payload), "packages": [{
                               "name": "systemd", "version": "257.5-1", "architecture": "amd64",
                               "fileName": "systemd_257.5-1_amd64.deb", "archiveSha256": "f" * 64,
                               "fileCount": 1, "expandedBytes": len(payload)}],
                           "omittedSymlinkCount": 1, "omittedSymlinks": [omission]}
                if mutate:
                    mutate(receipt)
                (acquired / publisher._ACQUIRER.RECEIPT_FILENAME).write_text(
                    json.dumps(receipt, separators=(",", ":")) + "\n", encoding="utf-8")
                if add_target:
                    target = acquired / "etc/modules"
                    target.parent.mkdir(parents=True)
                    target.write_bytes(b"present")
                return publisher.verify_system_acquisition(manifest_path, acquired)

        _, receipt, _, _ = run_case()
        self.assertEqual(publisher._ACQUIRER.RECEIPT_SCHEMA_V4, receipt["schema"])
        self.assertEqual("unowned-system-config-alias", receipt["omittedSymlinks"][0]["reason"])
        for mutations in (
            lambda r: r["omittedSymlinks"][0].update(path="etc/modules-load.d/other.conf"),
            lambda r: r["omittedSymlinks"][0].update(target="../other"),
            lambda r: r["omittedSymlinks"][0]["package"].update(name="systemd-extra"),
        ):
            with self.assertRaisesRegex(ValueError, "reason does not match"):
                run_case(mutations)
        with self.assertRaisesRegex(ValueError, "present file"):
            run_case(add_target=True)

    def test_system_acquisition_v5_accepts_only_five_exact_systemd_dev_null_aliases(self):
        def run_case(paths=None, target="/dev/null", package_name="systemd"):
            with tempfile.TemporaryDirectory() as temporary:
                root = Path(temporary)
                acquired = root / "acquired"
                acquired.mkdir()
                package = {"name": "systemd", "version": "257.5-1", "architecture": "amd64",
                           "fileName": "systemd_257.5-1_amd64.deb", "url": "https://example.invalid/systemd.deb",
                           "sha256": "f" * 64}
                manifest = {"schema": publisher._ACQUIRER.MANIFEST_SCHEMA, "distribution": "ubuntu",
                            "release": "24.04", "architecture": "amd64", "packages": [package]}
                manifest_path = root / "inputs.json"
                manifest_bytes = json.dumps(manifest, separators=(",", ":")).encode()
                manifest_path.write_bytes(manifest_bytes)
                payload = b"tool"
                tool = acquired / "usr/bin/demo"
                tool.parent.mkdir(parents=True)
                tool.write_bytes(payload)
                rows = [{"path": "usr/bin/demo", "bytes": len(payload),
                         "sha256": hashlib.sha256(payload).hexdigest(), "executable": False}]
                chosen = sorted(publisher._ACQUIRER.SYSTEMD_MASK_ALIASES) if paths is None else paths
                omissions = [{"path": path, "target": target, "reason": "masked-device-alias",
                              "package": {"name": package_name, "version": "257.5-1", "architecture": "amd64",
                                          "fileName": "systemd_257.5-1_amd64.deb", "archiveSha256": "f" * 64}}
                             for path in chosen]
                receipt = {"schema": publisher._ACQUIRER.RECEIPT_SCHEMA_V5,
                           "manifestSha256": hashlib.sha256(manifest_bytes).hexdigest(),
                           "distribution": "ubuntu", "release": "24.04", "architecture": "amd64",
                           "dpkgDebVersion": "dpkg-deb test",
                           "treeSha256": hashlib.sha256(json.dumps(rows, separators=(",", ":")).encode()).hexdigest(),
                           "fileCount": 1, "totalBytes": len(payload), "packages": [{
                               "name": "systemd", "version": "257.5-1", "architecture": "amd64",
                               "fileName": "systemd_257.5-1_amd64.deb", "archiveSha256": "f" * 64,
                               "fileCount": 1, "expandedBytes": len(payload)}],
                           "omittedSymlinkCount": len(omissions), "omittedSymlinks": omissions}
                (acquired / publisher._ACQUIRER.RECEIPT_FILENAME).write_text(
                    json.dumps(receipt, separators=(",", ":")) + "\n", encoding="utf-8")
                return publisher.verify_system_acquisition(manifest_path, acquired)

        _, receipt, _, _ = run_case()
        self.assertEqual(publisher._ACQUIRER.RECEIPT_SCHEMA_V5, receipt["schema"])
        self.assertEqual(5, receipt["omittedSymlinkCount"])
        for paths, target, package_name in (
            (["usr/lib/systemd/system/near.service"], "/dev/null", "systemd"),
            ([sorted(publisher._ACQUIRER.SYSTEMD_MASK_ALIASES)[0]], "/dev/zero", "systemd"),
            ([sorted(publisher._ACQUIRER.SYSTEMD_MASK_ALIASES)[0]], "/dev/null", "systemd-extra"),
        ):
            with self.assertRaisesRegex(ValueError, "reason does not match"):
                run_case(paths=paths, target=target, package_name=package_name)

    def test_system_acquisition_v6_requires_exact_systemd_user_directory_target(self):
        def run_case(path="etc/xdg/systemd/user", target="../../systemd/user", package_name="systemd",
                     target_kind="directory"):
            with tempfile.TemporaryDirectory() as temporary:
                root = Path(temporary)
                acquired = root / "acquired"
                acquired.mkdir()
                if target_kind == "directory":
                    (acquired / "etc/systemd/user").mkdir(parents=True)
                elif target_kind == "file":
                    target_file = acquired / "etc/systemd/user"
                    target_file.parent.mkdir(parents=True)
                    target_file.write_bytes(b"not-directory")
                package = {"name": "systemd", "version": "257.5-1", "architecture": "amd64",
                           "fileName": "systemd_257.5-1_amd64.deb", "url": "https://example.invalid/systemd.deb",
                           "sha256": "f" * 64}
                manifest = {"schema": publisher._ACQUIRER.MANIFEST_SCHEMA, "distribution": "ubuntu",
                            "release": "24.04", "architecture": "amd64", "packages": [package]}
                manifest_path = root / "inputs.json"
                manifest_bytes = json.dumps(manifest, separators=(",", ":")).encode()
                manifest_path.write_bytes(manifest_bytes)
                payload = b"tool"
                tool = acquired / "usr/bin/demo"
                tool.parent.mkdir(parents=True)
                tool.write_bytes(payload)
                rows = [{"path": "usr/bin/demo", "bytes": len(payload),
                         "sha256": hashlib.sha256(payload).hexdigest(), "executable": False}]
                omission = {"path": path, "target": target, "reason": "systemd-user-directory-alias",
                            "package": {"name": package_name, "version": "257.5-1", "architecture": "amd64",
                                        "fileName": "systemd_257.5-1_amd64.deb", "archiveSha256": "f" * 64}}
                receipt = {"schema": publisher._ACQUIRER.RECEIPT_SCHEMA_V6,
                           "manifestSha256": hashlib.sha256(manifest_bytes).hexdigest(),
                           "distribution": "ubuntu", "release": "24.04", "architecture": "amd64",
                           "dpkgDebVersion": "dpkg-deb test",
                           "treeSha256": hashlib.sha256(json.dumps(rows, separators=(",", ":")).encode()).hexdigest(),
                           "fileCount": 1, "totalBytes": len(payload), "packages": [{
                               "name": "systemd", "version": "257.5-1", "architecture": "amd64",
                               "fileName": "systemd_257.5-1_amd64.deb", "archiveSha256": "f" * 64,
                               "fileCount": 1, "expandedBytes": len(payload)}],
                           "omittedSymlinkCount": 1, "omittedSymlinks": [omission]}
                (acquired / publisher._ACQUIRER.RECEIPT_FILENAME).write_text(
                    json.dumps(receipt, separators=(",", ":")) + "\n", encoding="utf-8")
                return publisher.verify_system_acquisition(manifest_path, acquired)

        _, receipt, _, _ = run_case()
        self.assertEqual(publisher._ACQUIRER.RECEIPT_SCHEMA_V6, receipt["schema"])
        for kwargs in ({"path": "etc/xdg/systemd/other"}, {"target": "../../systemd/other"},
                       {"package_name": "systemd-extra"}):
            with self.assertRaisesRegex(ValueError, "reason does not match"):
                run_case(**kwargs)
        with self.assertRaisesRegex(ValueError, "in-tree directory"):
            run_case(target_kind="absent")
        with self.assertRaisesRegex(ValueError, "in-tree directory|present file"):
            run_case(target_kind="file")

    def test_system_acquisition_v7_accepts_only_exact_unowned_environment_alias(self):
        def run_case(path="usr/lib/environment.d/99-environment.conf", target="/etc/environment",
                     package_name="systemd", add_target=False):
            with tempfile.TemporaryDirectory() as temporary:
                root = Path(temporary)
                acquired = root / "acquired"
                acquired.mkdir()
                package = {"name": "systemd", "version": "257.5-1", "architecture": "amd64",
                           "fileName": "systemd_257.5-1_amd64.deb", "url": "https://example.invalid/systemd.deb",
                           "sha256": "f" * 64}
                manifest = {"schema": publisher._ACQUIRER.MANIFEST_SCHEMA, "distribution": "ubuntu",
                            "release": "24.04", "architecture": "amd64", "packages": [package]}
                manifest_path = root / "inputs.json"
                manifest_bytes = json.dumps(manifest, separators=(",", ":")).encode()
                manifest_path.write_bytes(manifest_bytes)
                payload = b"tool"
                tool = acquired / "usr/bin/demo"
                tool.parent.mkdir(parents=True)
                tool.write_bytes(payload)
                rows = [{"path": "usr/bin/demo", "bytes": len(payload),
                         "sha256": hashlib.sha256(payload).hexdigest(), "executable": False}]
                omission = {"path": path, "target": target, "reason": "unowned-system-config-alias",
                            "package": {"name": package_name, "version": "257.5-1", "architecture": "amd64",
                                        "fileName": "systemd_257.5-1_amd64.deb", "archiveSha256": "f" * 64}}
                receipt = {"schema": publisher._ACQUIRER.RECEIPT_SCHEMA_V7,
                           "manifestSha256": hashlib.sha256(manifest_bytes).hexdigest(),
                           "distribution": "ubuntu", "release": "24.04", "architecture": "amd64",
                           "dpkgDebVersion": "dpkg-deb test",
                           "treeSha256": hashlib.sha256(json.dumps(rows, separators=(",", ":")).encode()).hexdigest(),
                           "fileCount": 1, "totalBytes": len(payload), "packages": [{
                               "name": "systemd", "version": "257.5-1", "architecture": "amd64",
                               "fileName": "systemd_257.5-1_amd64.deb", "archiveSha256": "f" * 64,
                               "fileCount": 1, "expandedBytes": len(payload)}],
                           "omittedSymlinkCount": 1, "omittedSymlinks": [omission]}
                (acquired / publisher._ACQUIRER.RECEIPT_FILENAME).write_text(
                    json.dumps(receipt, separators=(",", ":")) + "\n", encoding="utf-8")
                if add_target:
                    target_file = acquired / "etc/environment"
                    target_file.parent.mkdir(parents=True)
                    target_file.write_bytes(b"machine")
                return publisher.verify_system_acquisition(manifest_path, acquired)

        _, receipt, _, _ = run_case()
        self.assertEqual(publisher._ACQUIRER.RECEIPT_SCHEMA_V7, receipt["schema"])
        for kwargs in ({"path": "usr/lib/environment.d/other.conf"}, {"target": "/etc/other"},
                       {"package_name": "systemd-extra"}):
            with self.assertRaisesRegex(ValueError, "reason does not match"):
                run_case(**kwargs)
        with self.assertRaisesRegex(ValueError, "present file"):
            run_case(add_target=True)

    def test_system_acquisition_v8_accepts_bounded_exact_coreutils_locale_aliases(self):
        def run_case(locales=("en", "pt_BR"), path_template="usr/share/locale/{}/LC_TIME/coreutils.mo",
                     target="../LC_MESSAGES/coreutils.mo", package_name="gnu-coreutils", add_target=False):
            with tempfile.TemporaryDirectory() as temporary:
                root = Path(temporary)
                acquired = root / "acquired"
                acquired.mkdir()
                package = {"name": "gnu-coreutils", "version": "9.5-1", "architecture": "amd64",
                           "fileName": "gnu-coreutils_9.5-1_amd64.deb", "url": "https://example.invalid/coreutils.deb",
                           "sha256": "e" * 64}
                manifest = {"schema": publisher._ACQUIRER.MANIFEST_SCHEMA, "distribution": "ubuntu",
                            "release": "24.04", "architecture": "amd64", "packages": [package]}
                manifest_path = root / "inputs.json"
                manifest_bytes = json.dumps(manifest, separators=(",", ":")).encode()
                manifest_path.write_bytes(manifest_bytes)
                payload = b"tool"
                tool = acquired / "usr/bin/demo"
                tool.parent.mkdir(parents=True)
                tool.write_bytes(payload)
                rows = [{"path": "usr/bin/demo", "bytes": len(payload),
                         "sha256": hashlib.sha256(payload).hexdigest(), "executable": False}]
                omissions = [{"path": path_template.format(locale), "target": target,
                              "reason": "locale-catalog-alias",
                              "package": {"name": package_name, "version": "9.5-1", "architecture": "amd64",
                                          "fileName": "gnu-coreutils_9.5-1_amd64.deb", "archiveSha256": "e" * 64}}
                             for locale in locales]
                receipt = {"schema": publisher._ACQUIRER.RECEIPT_SCHEMA_V8,
                           "manifestSha256": hashlib.sha256(manifest_bytes).hexdigest(),
                           "distribution": "ubuntu", "release": "24.04", "architecture": "amd64",
                           "dpkgDebVersion": "dpkg-deb test",
                           "treeSha256": hashlib.sha256(json.dumps(rows, separators=(",", ":")).encode()).hexdigest(),
                           "fileCount": 1, "totalBytes": len(payload), "packages": [{
                               "name": "gnu-coreutils", "version": "9.5-1", "architecture": "amd64",
                               "fileName": "gnu-coreutils_9.5-1_amd64.deb", "archiveSha256": "e" * 64,
                               "fileCount": 1, "expandedBytes": len(payload)}],
                           "omittedSymlinkCount": len(omissions), "omittedSymlinks": omissions}
                (acquired / publisher._ACQUIRER.RECEIPT_FILENAME).write_text(
                    json.dumps(receipt, separators=(",", ":")) + "\n", encoding="utf-8")
                if add_target:
                    target_file = acquired / "usr/share/locale/en/LC_MESSAGES/coreutils.mo"
                    target_file.parent.mkdir(parents=True)
                    target_file.write_bytes(b"present")
                return publisher.verify_system_acquisition(manifest_path, acquired)

        _, receipt, _, _ = run_case()
        self.assertEqual(publisher._ACQUIRER.RECEIPT_SCHEMA_V8, receipt["schema"])
        for kwargs in ({"locales": ("en_US",)}, {"locales": ("en",), "target": "../LC_MESSAGES/other.mo"},
                       {"locales": ("en",), "package_name": "coreutils"}):
            with self.assertRaisesRegex(ValueError, "reason does not match"):
                run_case(**kwargs)
        overbound = tuple(chr(97 + index // 26) + chr(97 + index % 26) for index in range(65))
        with self.assertRaisesRegex(ValueError, "locale catalog omission count"):
            run_case(locales=overbound)
        with self.assertRaisesRegex(ValueError, "present file"):
            run_case(locales=("en",), add_target=True)

    def test_system_acquisition_v9_requires_verified_signed_source_and_exact_receipt_pins(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            acquired = root / "acquired"
            acquired.mkdir()
            payload = b"bounded package tree"
            runtime_file = acquired / "usr/bin/demo"
            runtime_file.parent.mkdir(parents=True)
            runtime_file.write_bytes(payload)
            runtime_row = {"path": "usr/bin/demo", "bytes": len(payload),
                           "sha256": hashlib.sha256(payload).hexdigest(), "executable": False}
            package = {"name": "demo", "version": "1", "architecture": "amd64",
                       "fileName": "demo_1_amd64.deb", "url": "https://archive.ubuntu.com/ubuntu/pool/main/d/demo/demo_1_amd64.deb",
                       "sha256": "a" * 64}
            manifest = {"schema": publisher._ACQUIRER.MANIFEST_SCHEMA, "distribution": "ubuntu",
                        "release": "26.04", "architecture": "amd64", "packages": [package]}
            manifest_path = root / "inputs.json"
            manifest_bytes = json.dumps(manifest, separators=(",", ":")).encode()
            manifest_path.write_bytes(manifest_bytes)
            source_path = root / "source-evidence.tar.gz"
            source_bytes = b"verified signed source snapshot bytes"
            source_path.write_bytes(source_bytes)
            source_sha = hashlib.sha256(source_bytes).hexdigest()
            snapshot_sha = "b" * 64
            tree_sha = hashlib.sha256(json.dumps([runtime_row], separators=(",", ":")).encode()).hexdigest()
            receipt = {"schema": publisher._ACQUIRER.RECEIPT_SCHEMA_V9,
                       "manifestSha256": hashlib.sha256(manifest_bytes).hexdigest(),
                       "distribution": "ubuntu", "release": "26.04", "architecture": "amd64",
                       "dpkgDebVersion": "dpkg-deb test", "treeSha256": tree_sha,
                       "fileCount": 1, "totalBytes": len(payload), "packages": [{
                           "name": "demo", "version": "1", "architecture": "amd64",
                           "fileName": "demo_1_amd64.deb", "archiveSha256": "a" * 64,
                           "fileCount": 1, "expandedBytes": len(payload)}],
                       "omittedSymlinkCount": 0, "omittedSymlinks": [],
                       "sourceEvidenceSha256": source_sha, "sourceSnapshotSha256": snapshot_sha,
                       "repositorySignerFingerprint": publisher._SOURCE_VERIFIER.UBUNTU_ARCHIVE_FINGERPRINT}
            (acquired / publisher._ACQUIRER.RECEIPT_FILENAME).write_text(
                json.dumps(receipt, separators=(",", ":")), encoding="utf-8")
            verified = {"status": "Verified", "sourceSnapshotSha256": snapshot_sha,
                        "packageManifestSha256": hashlib.sha256(manifest_bytes).hexdigest(),
                        "packageCount": 1, "repositoryCount": 2, "indexCount": 3}
            with mock.patch.object(publisher._SOURCE_VERIFIER, "verify_snapshot", return_value=verified):
                _, observed, _, _ = publisher.verify_system_acquisition(manifest_path, acquired, source_path)
                self.assertEqual(publisher._ACQUIRER.RECEIPT_SCHEMA_V9, observed["schema"])

                receipt["sourceSnapshotSha256"] = "c" * 64
                (acquired / publisher._ACQUIRER.RECEIPT_FILENAME).write_text(
                    json.dumps(receipt, separators=(",", ":")), encoding="utf-8")
                with self.assertRaisesRegex(ValueError, "source evidence pins"):
                    publisher.verify_system_acquisition(manifest_path, acquired, source_path)
                with self.assertRaisesRegex(ValueError, "requires source evidence"):
                    publisher.verify_system_acquisition(manifest_path, acquired)

    def test_cli_publishes_route_v3_lock_with_core_toolchain_and_runtime_atomically(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            core, capture, system, python = [root / name for name in ("core", "capture", "system", "python")]
            core_paths = sorted((publisher.REQUIRED - publisher.SYSTEM_RUNTIME_PATHS -
                                 {"capture/dotnet/dotnet"}) | {"core/CircuitWeave.Cli"})
            core_rows = []
            for relative in core_paths:
                source_relative = relative.removeprefix("core/")
                path = core / source_relative
                data = relative.encode()
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(data)
                core_rows.append({"path": source_relative, "bytes": len(data), "sha256": hashlib.sha256(data).hexdigest()})
            core_lock = root / "core-lock.json"
            core_lock.write_text(json.dumps({"schema": "circuitweave.csharp-hls-runtime-lock/v2", "rid": "linux-x64",
                "selfContained": True, "sourceHead": "a" * 40, "sourceSnapshotSha256": "b" * 64,
                "buildToolchain": BUILD_TOOLCHAIN,
                "fileCount": len(core_rows), "totalBytes": sum(row["bytes"] for row in core_rows), "files": core_rows}),
                encoding="utf-8")

            capture_rows = []
            for relative in ("dotnet", "sdk/11.0.100/MSBuild.dll"):
                path = capture / relative
                data = relative.encode()
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(data)
                capture_rows.append({"path": relative, "bytes": len(data), "sha256": hashlib.sha256(data).hexdigest(),
                                     "executable": relative == "dotnet"})
            capture_lock = root / "capture-lock.json"
            capture_lock.write_text(json.dumps({"schema": "circuitweave.csharp-hls-capture-runtime-lock/v3",
                "rid": "linux-x64", "sdkVersion": "11.0.100",
                "acquisition": {"schema": "circuitweave.csharp-hls-capture-runtime-acquisition/v2",
                                "receiptSha256": "c" * 64, "manifestSha256": "d" * 64, "treeSha256": "e" * 64},
                "fileCount": len(capture_rows), "totalBytes": sum(row["bytes"] for row in capture_rows),
                "files": capture_rows}, separators=(",", ":")), encoding="utf-8")

            system_rows = []
            for relative in sorted(publisher.SYSTEM_RUNTIME_PATHS - {"usr/bin/python3"}):
                path = system / relative
                data = relative.encode()
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(data)
                system_rows.append({"path": relative, "length": len(data), "sha256": hashlib.sha256(data).hexdigest()})
            system_lock = root / "system-lock.json"
            system_lock.write_text(json.dumps(system_rows, separators=(",", ":")), encoding="utf-8")
            for relative in ("usr/bin/python3", "usr/lib/python3.14/os.py"):
                path = python / relative
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(relative.encode())

            bundle = root / "bundle"
            result = subprocess.run([sys.executable, str(SCRIPT), "--core-runtime", str(core), "--core-lock", str(core_lock),
                "--capture-runtime", str(capture), "--capture-lock", str(capture_lock),
                "--system-runtime", str(system), "--system-lock", str(system_lock), "--python-runtime", str(python),
                "--bundle-dir", str(bundle), "--staging-parent", str(root)], capture_output=True, text=True)
            self.assertEqual(result.returncode, 0, result.stderr)
            summary = json.loads(result.stdout)
            lock_path = bundle / "csharp-hls-generator-route-runtime-lock.json"
            self.assertTrue((bundle / "runtime").is_dir())
            self.assertEqual(summary["runtimeDirectory"], str(bundle / "runtime"))
            self.assertEqual(summary["lockFilePath"], str(lock_path))
            lock = json.loads(lock_path.read_text(encoding="utf-8"))
            self.assertEqual(lock["schema"], "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v3")
            self.assertEqual(lock["sourceHead"], "a" * 40)
            self.assertEqual(lock["producerImageSha256"], summary["producerImageSha256"])
            self.assertEqual(lock["components"]["core"]["lockSha256"], hashlib.sha256(core_lock.read_bytes()).hexdigest())
            self.assertEqual(lock["components"]["core"]["buildToolchain"], BUILD_TOOLCHAIN)
            self.assertFalse((root / "bundle.lock.json").exists())

            capture_tree_rows = [{"path": row["path"], "bytes": row["bytes"],
                                  "sha256": row["sha256"], "executable": row["executable"]}
                                 for row in capture_rows]
            capture_tree_sha = hashlib.sha256(json.dumps(capture_tree_rows, separators=(",", ":")).encode()).hexdigest()
            capture_total = sum(row["bytes"] for row in capture_rows)
            sdk_rows = [{"path": row["path"].removeprefix("sdk/11.0.100/"), "kind": "file",
                         "bytes": row["bytes"], "sha256": row["sha256"], "executable": row["executable"]}
                        for row in capture_rows if row["path"].startswith("sdk/11.0.100/")]
            sdk_tree_sha = hashlib.sha256(b"circuitweave-csharp-hls-sdk-tree/v1\n" +
                json.dumps(sdk_rows, separators=(",", ":")).encode()).hexdigest()
            capture_doc = json.loads(capture_lock.read_text(encoding="utf-8"))
            capture_doc["acquisition"].update({"receiptFile": "csharp-hls-capture-runtime-acquisition-receipt.json",
                "fileCount": len(capture_rows), "totalBytes": capture_total, "treeSha256": capture_tree_sha})
            capture_lock.write_text(json.dumps(capture_doc, separators=(",", ":")), encoding="utf-8")
            capture_lock_sha = hashlib.sha256(capture_lock.read_bytes()).hexdigest()
            core_v3 = json.loads(core_lock.read_text(encoding="utf-8"))
            capture_acquisition = {"lockSha256": capture_lock_sha, "receiptSha256": "c" * 64,
                "manifestSha256": "d" * 64, "treeSha256": capture_tree_sha,
                "fileCount": len(capture_rows), "totalBytes": capture_total}
            v3_toolchain = {**BUILD_TOOLCHAIN, "schema": "circuitweave.csharp-hls-build-toolchain/v2",
                "sdkTreeSha256": sdk_tree_sha, "sdkFileCount": len(sdk_rows),
                "sdkTotalBytes": sum(row["bytes"] for row in sdk_rows),
                "captureAcquisition": capture_acquisition}
            core_v3.update({"schema": "circuitweave.csharp-hls-runtime-lock/v4", "buildToolchain": v3_toolchain})
            core_mapped_rows = [(row["path"], core.joinpath(*row["path"].split("/")), row["bytes"],
                                 row["sha256"], False) for row in core_v3["files"]]
            core_v3["producerImageSha256"] = publisher.producer_image_sha256(
                core_mapped_rows, core_v3["sourceSnapshotSha256"])
            core_lock.write_text(json.dumps(core_v3, separators=(",", ":")), encoding="utf-8")
            linked_bundle = root / "linked-bundle"
            linked = subprocess.run([sys.executable, str(SCRIPT), "--core-runtime", str(core), "--core-lock", str(core_lock),
                "--capture-runtime", str(capture), "--capture-lock", str(capture_lock),
                "--system-runtime", str(system), "--system-lock", str(system_lock), "--python-runtime", str(python),
                "--bundle-dir", str(linked_bundle), "--staging-parent", str(root)], capture_output=True, text=True)
            self.assertEqual(linked.returncode, 0, linked.stderr)
            linked_lock = json.loads((linked_bundle / "csharp-hls-generator-route-runtime-lock.json").read_text())
            self.assertEqual(publisher.SCHEMA_V8, linked_lock["schema"])
            self.assertEqual(publisher.PATH_ENCODING, linked_lock["pathEncoding"])
            self.assertEqual(capture_acquisition, linked_lock["components"]["core"]["buildToolchain"]["captureAcquisition"])
            self.assertEqual(capture_acquisition["fileCount"], linked_lock["components"]["capture"]["fileCount"])

            for binding_field, wrong_value in (("lockSha256", "0" * 64), ("receiptSha256", "0" * 64),
                    ("manifestSha256", "0" * 64), ("treeSha256", "0" * 64),
                    ("fileCount", capture_acquisition["fileCount"] + 1),
                    ("totalBytes", capture_acquisition["totalBytes"] + 1)):
                mutated_core = json.loads(json.dumps(core_v3))
                mutated_core["buildToolchain"]["captureAcquisition"][binding_field] = wrong_value
                core_lock.write_text(json.dumps(mutated_core, separators=(",", ":")), encoding="utf-8")
                refused = subprocess.run([sys.executable, str(SCRIPT), "--core-runtime", str(core), "--core-lock", str(core_lock),
                    "--capture-runtime", str(capture), "--capture-lock", str(capture_lock),
                    "--system-runtime", str(system), "--system-lock", str(system_lock), "--python-runtime", str(python),
                    "--bundle-dir", str(root / ("refused-" + binding_field)), "--staging-parent", str(root)],
                    capture_output=True, text=True)
                self.assertEqual(2, refused.returncode)
                self.assertIn("capture-acquisition binding", refused.stderr)
            core_lock.write_text(json.dumps(core_v3, separators=(",", ":")), encoding="utf-8")

            legacy_doc = json.loads(core_lock.read_text(encoding="utf-8"))
            legacy_doc["schema"] = "circuitweave.csharp-hls-runtime-lock/v1"
            legacy_doc.pop("buildToolchain")
            legacy_doc.pop("producerImageSha256")
            core_lock.write_text(json.dumps(legacy_doc, separators=(",", ":")), encoding="utf-8")
            legacy_bundle = root / "legacy-bundle"
            legacy = subprocess.run([sys.executable, str(SCRIPT), "--core-runtime", str(core), "--core-lock", str(core_lock),
                "--capture-runtime", str(capture), "--capture-lock", str(capture_lock),
                "--system-runtime", str(system), "--system-lock", str(system_lock), "--python-runtime", str(python),
                "--bundle-dir", str(legacy_bundle), "--staging-parent", str(root)], capture_output=True, text=True)
            self.assertEqual(legacy.returncode, 0, legacy.stderr)
            legacy_lock = json.loads((legacy_bundle / "csharp-hls-generator-route-runtime-lock.json").read_text(encoding="utf-8"))
            self.assertEqual(legacy_lock["schema"], "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v2")
            self.assertNotIn("buildToolchain", legacy_lock["components"]["core"])

    def test_v4_carries_system_acquisition_artifacts_and_refuses_tree_drift(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            core, capture, system, python, acquired = [root / name for name in
                ("core", "capture", "system", "python", "acquired")]
            core_paths = sorted((publisher.REQUIRED - publisher.SYSTEM_RUNTIME_PATHS -
                                 {"capture/dotnet/dotnet"}) | {"core/CircuitWeave.Cli"})
            core_rows = []
            for relative in core_paths:
                source_relative = relative.removeprefix("core/")
                path = core / source_relative
                data = relative.encode()
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(data)
                core_rows.append({"path": source_relative, "bytes": len(data), "sha256": hashlib.sha256(data).hexdigest()})
            core_lock = root / "core-lock.json"
            core_lock.write_text(json.dumps({"schema": "circuitweave.csharp-hls-runtime-lock/v2", "rid": "linux-x64",
                "selfContained": True, "sourceHead": "a" * 40, "sourceSnapshotSha256": "b" * 64,
                "buildToolchain": BUILD_TOOLCHAIN,
                "fileCount": len(core_rows), "totalBytes": sum(row["bytes"] for row in core_rows), "files": core_rows}),
                encoding="utf-8")

            capture_rows = []
            for relative in ("dotnet", "sdk/11.0.100/MSBuild.dll"):
                path = capture / relative
                data = relative.encode()
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(data)
                capture_rows.append({"path": relative, "bytes": len(data), "sha256": hashlib.sha256(data).hexdigest(),
                                     "executable": relative == "dotnet"})
            capture_lock = root / "capture-lock.json"
            capture_lock.write_text(json.dumps({"schema": "circuitweave.csharp-hls-capture-runtime-lock/v3",
                "rid": "linux-x64", "sdkVersion": "11.0.100",
                "acquisition": {"schema": "circuitweave.csharp-hls-capture-runtime-acquisition/v2",
                                "receiptSha256": "c" * 64, "manifestSha256": "d" * 64, "treeSha256": "e" * 64},
                "fileCount": len(capture_rows), "totalBytes": sum(row["bytes"] for row in capture_rows),
                "files": capture_rows}, separators=(",", ":")), encoding="utf-8")

            system_rows = []
            for relative in sorted(publisher.SYSTEM_RUNTIME_PATHS - {"usr/bin/python3"}):
                path = system / relative
                data = relative.encode()
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(data)
                system_rows.append({"path": relative, "length": len(data), "sha256": hashlib.sha256(data).hexdigest()})
            system_lock = root / "system-lock.json"
            system_lock.write_text(json.dumps(system_rows, separators=(",", ":")), encoding="utf-8")
            for relative in ("usr/bin/python3", "usr/lib/python3.14/os.py"):
                path = python / relative
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(relative.encode())

            archive_hash = "f" * 64
            manifest = {"schema": publisher._ACQUIRER.MANIFEST_SCHEMA, "distribution": "ubuntu",
                        "release": "24.04", "architecture": "amd64", "packages": [{
                            "name": "coreutils", "version": "9.4-3ubuntu6", "architecture": "amd64",
                            "fileName": "coreutils_9.4-3ubuntu6_amd64.deb",
                            "url": "https://archive.ubuntu.com/ubuntu/pool/main/c/coreutils/coreutils.deb",
                            "sha256": archive_hash}]}
            manifest_path = root / "system-inputs.json"
            manifest_path.write_text(json.dumps(manifest, separators=(",", ":")), encoding="utf-8")
            acquired_rows = []
            for row in system_rows:
                relative = row["path"]
                acquired_file = acquired / relative
                acquired_file.parent.mkdir(parents=True, exist_ok=True)
                payload = (system / relative).read_bytes()
                acquired_file.write_bytes(payload)
                acquired_rows.append({"path": relative, "bytes": len(payload),
                    "sha256": hashlib.sha256(payload).hexdigest(), "executable": False})
            for relative, python_source, _size, _digest, executable in publisher.python_rows(python):
                acquired_file = acquired / relative
                acquired_file.parent.mkdir(parents=True, exist_ok=True)
                shutil.copyfile(python_source, acquired_file)
                os.chmod(acquired_file, 0o755 if executable else 0o644)
                payload = acquired_file.read_bytes()
                acquired_rows.append({"path": relative, "bytes": len(payload),
                    "sha256": hashlib.sha256(payload).hexdigest(),
                    "executable": bool(acquired_file.stat().st_mode & 0o111)})
            acquired_rows.sort(key=lambda row: row["path"].encode("utf-8"))
            acquired_payload = (acquired / system_rows[0]["path"]).read_bytes()
            acquired_file = acquired / system_rows[0]["path"]
            acquired_total = sum(row["bytes"] for row in acquired_rows)
            tree_sha = hashlib.sha256(json.dumps(acquired_rows, ensure_ascii=False,
                separators=(",", ":")).encode()).hexdigest()
            manifest_sha = hashlib.sha256(manifest_path.read_bytes()).hexdigest()
            receipt = {"schema": publisher._ACQUIRER.RECEIPT_SCHEMA, "manifestSha256": manifest_sha,
                       "distribution": "ubuntu", "release": "24.04", "architecture": "amd64",
                       "dpkgDebVersion": "dpkg-deb 1.22.6", "treeSha256": tree_sha,
                       "fileCount": len(acquired_rows), "totalBytes": acquired_total, "packages": [{
                           "name": "coreutils", "version": "9.4-3ubuntu6", "architecture": "amd64",
                           "fileName": "coreutils_9.4-3ubuntu6_amd64.deb", "archiveSha256": archive_hash,
                           "fileCount": len(acquired_rows), "expandedBytes": acquired_total}]}
            receipt_bytes = (json.dumps(receipt, separators=(",", ":")) + "\n").encode()
            (acquired / publisher._ACQUIRER.RECEIPT_FILENAME).write_bytes(receipt_bytes)

            bundle = root / "bundle"
            command = [sys.executable, str(SCRIPT), "--core-runtime", str(core), "--core-lock", str(core_lock),
                "--capture-runtime", str(capture), "--capture-lock", str(capture_lock),
                "--system-runtime", str(system), "--system-lock", str(system_lock), "--python-runtime", str(python),
                "--system-acquisition-manifest", str(manifest_path), "--system-acquired-runtime", str(acquired),
                "--bundle-dir", str(bundle), "--staging-parent", str(root)]
            result = subprocess.run(command, capture_output=True, text=True)
            self.assertEqual(result.returncode, 0, result.stderr)
            lock_path = bundle / "csharp-hls-generator-route-runtime-lock.json"
            lock = json.loads(lock_path.read_text(encoding="utf-8"))
            self.assertEqual(lock["schema"], publisher.SCHEMA_V4)
            component = lock["components"]["system"]
            self.assertEqual(component["treeSha256"], tree_sha)
            runtime = bundle / "runtime"
            self.assertEqual((runtime / component["lockPath"]).read_bytes(), system_lock.read_bytes())
            self.assertEqual((runtime / component["manifestPath"]).read_bytes(), manifest_path.read_bytes())
            self.assertEqual((runtime / component["receiptPath"]).read_bytes(), receipt_bytes)
            self.assertIn(component["receiptPath"], {row["path"] for row in lock["files"]})

            acquired_file.write_bytes(b"drift")
            refused = subprocess.run(command[:-4] + ["--bundle-dir", str(root / "drift-bundle"),
                "--staging-parent", str(root)], capture_output=True, text=True)
            self.assertEqual(refused.returncode, 2)
            self.assertIn("does not match its receipt", refused.stderr)

            acquired_file.write_bytes(acquired_payload)
            manifest["release"] = "26.04"
            manifest_path.write_text(json.dumps(manifest, separators=(",", ":")), encoding="utf-8")
            manifest_bytes = manifest_path.read_bytes()
            source_path = root / "source-evidence.tar.gz"
            source_bytes = b"synthetic verified Ubuntu source evidence"
            source_path.write_bytes(source_bytes)
            source_snapshot_sha = "9" * 64
            # POSIX permits backslashes in path components, but Windows treats them as
            # separators before the publisher can inspect the tree. The codec's dedicated
            # tests above still cover literal backslash encoding; use a Windows-safe
            # component here so this filesystem round-trip fixture is portable.
            posix_name = ("system-systemd\\x2dmute@0[Å]%name.slice" if os.name == "posix"
                          else "system-systemd-x2dmute@0[Å]%name.slice")
            raw_posix_path = "usr/lib/systemd/system/" + posix_name
            source_posix_path = system.joinpath(*raw_posix_path.split("/"))
            source_posix_path.parent.mkdir(parents=True, exist_ok=True)
            posix_payload = b"literal POSIX path from acquired package"
            source_posix_path.write_bytes(posix_payload)
            encoded_posix_path = publisher.encode_portable_posix_path(raw_posix_path)
            system_rows.append({"path": encoded_posix_path, "length": len(posix_payload),
                                "sha256": hashlib.sha256(posix_payload).hexdigest()})
            system_rows.sort(key=lambda row: row["path"].encode("utf-8"))
            system_lock.write_text(json.dumps(system_rows, separators=(",", ":")), encoding="utf-8")
            acquired_posix_path = acquired.joinpath(*raw_posix_path.split("/"))
            acquired_posix_path.parent.mkdir(parents=True, exist_ok=True)
            acquired_posix_path.write_bytes(posix_payload)
            acquired_rows.append({"path": raw_posix_path, "bytes": len(posix_payload),
                "sha256": hashlib.sha256(posix_payload).hexdigest(), "executable": False})
            acquired_rows.sort(key=lambda row: row["path"].encode("utf-8"))
            acquired_total = sum(row["bytes"] for row in acquired_rows)
            tree_sha = hashlib.sha256(json.dumps(acquired_rows, ensure_ascii=False,
                separators=(",", ":")).encode()).hexdigest()
            receipt = {"schema": publisher._ACQUIRER.RECEIPT_SCHEMA_V9,
                "manifestSha256": hashlib.sha256(manifest_bytes).hexdigest(),
                "distribution": "ubuntu", "release": "26.04", "architecture": "amd64",
                "dpkgDebVersion": "dpkg-deb 1.22.6", "treeSha256": tree_sha,
                "fileCount": len(acquired_rows), "totalBytes": acquired_total, "packages": [{
                    "name": "coreutils", "version": "9.4-3ubuntu6", "architecture": "amd64",
                    "fileName": "coreutils_9.4-3ubuntu6_amd64.deb", "archiveSha256": archive_hash,
                    "fileCount": len(acquired_rows), "expandedBytes": acquired_total}],
                "omittedSymlinkCount": 0, "omittedSymlinks": [],
                "sourceEvidenceSha256": hashlib.sha256(source_bytes).hexdigest(),
                "sourceSnapshotSha256": source_snapshot_sha,
                "repositorySignerFingerprint": publisher._SOURCE_VERIFIER.UBUNTU_ARCHIVE_FINGERPRINT}
            (acquired / publisher._ACQUIRER.RECEIPT_FILENAME).write_text(
                json.dumps(receipt, separators=(",", ":")), encoding="utf-8")
            verified = {"status": "Verified", "sourceSnapshotSha256": source_snapshot_sha,
                "packageManifestSha256": hashlib.sha256(manifest_bytes).hexdigest(),
                "packageCount": 1, "repositoryCount": 2, "indexCount": 3}
            command_v5 = command.copy()
            command_v5[command_v5.index("--bundle-dir") + 1] = str(root / "bundle-v5")
            command_v5.extend(["--system-source-evidence", str(source_path)])
            with mock.patch.object(publisher._SOURCE_VERIFIER, "verify_snapshot", return_value=verified), \
                 mock.patch.object(sys, "argv", [str(SCRIPT), *command_v5[2:]]), \
                 contextlib.redirect_stdout(io.StringIO()) as stdout:
                self.assertEqual(0, publisher.main(), stdout.getvalue())
            v5_bundle = root / "bundle-v5"
            v5_lock = json.loads((v5_bundle / "csharp-hls-generator-route-runtime-lock.json").read_text())
            self.assertEqual(publisher.SCHEMA_V7, v5_lock["schema"])
            self.assertEqual(publisher.PATH_ENCODING, v5_lock["pathEncoding"])
            v5_system = v5_lock["components"]["system"]
            self.assertEqual(hashlib.sha256(source_bytes).hexdigest(), v5_system["sourceEvidenceSha256"])
            self.assertEqual(source_snapshot_sha, v5_system["sourceSnapshotSha256"])
            self.assertEqual("provenance/system-runtime/source-evidence.tar.gz", v5_system["sourceEvidencePath"])
            self.assertEqual(source_bytes, (v5_bundle / "runtime" / v5_system["sourceEvidencePath"]).read_bytes())
            self.assertIn(v5_system["sourceEvidencePath"], {row["path"] for row in v5_lock["files"]})
            inventory_path = v5_system["packageFileInventoryPath"]
            inventory_bytes = (v5_bundle / "runtime" / inventory_path).read_bytes()
            self.assertEqual(hashlib.sha256(inventory_bytes).hexdigest(), v5_system["packageFileInventorySha256"])
            inventory = json.loads(inventory_bytes)
            self.assertEqual(publisher.SYSTEM_PACKAGE_FILE_INVENTORY_SCHEMA, inventory["schema"])
            self.assertIn(raw_posix_path, {row["path"] for row in inventory["files"]})
            self.assertEqual(tree_sha, hashlib.sha256(json.dumps(inventory["files"], ensure_ascii=False,
                separators=(",", ":")).encode()).hexdigest())
            self.assertIn(inventory_path, {row["path"] for row in v5_lock["files"]})
            route_posix = next(row for row in v5_lock["files"] if row["path"] == encoded_posix_path)
            self.assertEqual(len(posix_payload), route_posix["bytes"])
            self.assertEqual(hashlib.sha256(posix_payload).hexdigest(), route_posix["sha256"])
            materialized_posix_path = v5_bundle.joinpath("runtime", *raw_posix_path.split("/"))
            self.assertEqual(posix_payload, materialized_posix_path.read_bytes())

            python_source = python / "usr/lib/python3.14/os.py"
            original_python_bytes = python_source.read_bytes()
            for name, payload, message in (
                    ("python-byte-mismatch", original_python_bytes + b"mutated",
                     "Python runtime file is not covered by the verified package acquisition: usr/lib/python3.14/os.py"),
                    ("python-unowned-path", b"unowned",
                     "Python runtime file is not covered by the verified package acquisition: usr/lib/python3.14/unowned.py")):
                target_bundle = root / name
                refused_command = command.copy()
                refused_command[refused_command.index("--bundle-dir") + 1] = str(target_bundle)
                refused_command.extend(["--system-source-evidence", str(source_path)])
                if name == "python-byte-mismatch":
                    python_source.write_bytes(payload)
                else:
                    extra_python = python / "usr/lib/python3.14/unowned.py"
                    extra_python.write_bytes(payload)
                refused_stderr = io.StringIO()
                try:
                    with mock.patch.object(publisher._SOURCE_VERIFIER, "verify_snapshot", return_value=verified), \
                         mock.patch.object(sys, "argv", [str(SCRIPT), *refused_command[2:]]), \
                         contextlib.redirect_stderr(refused_stderr):
                        self.assertEqual(2, publisher.main())
                    self.assertIn(message, refused_stderr.getvalue())
                finally:
                    python_source.write_bytes(original_python_bytes)
                    extra_python_path = python / "usr/lib/python3.14/unowned.py"
                    if extra_python_path.exists():
                        extra_python_path.unlink()

            helper_row = next(row for row in system_rows if row["path"] == "usr/bin/cw-cgroup-dir")
            helper_path = system / helper_row["path"]
            helper_path.write_bytes(b"machine-local helper")
            helper_row["length"] = helper_path.stat().st_size
            helper_row["sha256"] = hashlib.sha256(helper_path.read_bytes()).hexdigest()
            system_lock.write_text(json.dumps(system_rows, separators=(",", ":")), encoding="utf-8")
            unowned_command = command.copy()
            unowned_command[unowned_command.index("--bundle-dir") + 1] = str(root / "unowned-bundle")
            unowned_command.extend(["--system-source-evidence", str(source_path)])
            unowned_stderr = io.StringIO()
            with mock.patch.object(publisher._SOURCE_VERIFIER, "verify_snapshot", return_value=verified), \
                 mock.patch.object(sys, "argv", [str(SCRIPT), *unowned_command[2:]]), \
                 contextlib.redirect_stderr(unowned_stderr):
                result = publisher.main()
            self.assertEqual(result, 2)
            self.assertIn("not covered by the verified package acquisition: usr/bin/cw-cgroup-dir",
                          unowned_stderr.getvalue())

    def test_refuses_stale_component_bytes_and_missing_python(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            source = root / "data"
            source.write_bytes(b"changed")
            with self.assertRaises(ValueError):
                publisher.copy_locked(root / "stage", [("core/file", source, 3,
                                                           hashlib.sha256(b"old").hexdigest(), False)])
            empty = root / "python"
            empty.mkdir()
            with self.assertRaises(ValueError):
                publisher.python_rows(empty)

    def test_v6_python_route_mode_policy_executes_only_the_interpreter(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            interpreter = root / "usr/bin/python3"
            interpreter.parent.mkdir(parents=True)
            interpreter.write_bytes(b"python")
            stdlib = root / "usr/lib/python3.14/encodings/rot_13.py"
            stdlib.parent.mkdir(parents=True)
            stdlib.write_bytes(b"module")
            os.chmod(stdlib, 0o755)  # Package mode is deliberately normalized in the route.
            rows = publisher.python_rows(root)
            publisher.verify_python_route_mode_policy(rows)
            self.assertTrue(next(row for row in rows if row[0] == "usr/bin/python3")[4])
            self.assertFalse(next(row for row in rows if row[0] == "usr/lib/python3.14/encodings/rot_13.py")[4])

            with self.assertRaisesRegex(ValueError, "missing its executable usr/bin/python3"):
                publisher.verify_python_route_mode_policy([row for row in rows if row[0] != "usr/bin/python3"])
            non_executable_interpreter = [
                (relative, source, size, digest, False if relative == "usr/bin/python3" else executable)
                for relative, source, size, digest, executable in rows]
            with self.assertRaisesRegex(ValueError, "route executable mode is invalid: usr/bin/python3"):
                publisher.verify_python_route_mode_policy(non_executable_interpreter)
            executable_stdlib = [
                (relative, source, size, digest, True if relative.endswith("rot_13.py") else executable)
                for relative, source, size, digest, executable in rows]
            with self.assertRaisesRegex(ValueError,
                                       "route executable mode is invalid: usr/lib/python3.14/encodings/rot_13.py"):
                publisher.verify_python_route_mode_policy(executable_stdlib)


if __name__ == "__main__":
    unittest.main()
