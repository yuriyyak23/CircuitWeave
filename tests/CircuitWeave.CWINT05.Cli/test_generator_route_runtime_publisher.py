import contextlib
import hashlib
import importlib.util
import io
import json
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

            legacy_doc = json.loads(core_lock.read_text(encoding="utf-8"))
            legacy_doc["schema"] = "circuitweave.csharp-hls-runtime-lock/v1"
            legacy_doc.pop("buildToolchain")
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
            acquired_rows.sort(key=lambda row: row["path"].encode("utf-8"))
            acquired_payload = (acquired / system_rows[0]["path"]).read_bytes()
            acquired_file = acquired / system_rows[0]["path"]
            acquired_total = sum(row["bytes"] for row in acquired_rows)
            tree_sha = hashlib.sha256(json.dumps(acquired_rows, separators=(",", ":")).encode()).hexdigest()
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
            self.assertEqual(publisher.SCHEMA_V6, v5_lock["schema"])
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
            self.assertEqual(tree_sha, hashlib.sha256(json.dumps(inventory["files"], ensure_ascii=False,
                separators=(",", ":")).encode()).hexdigest())
            self.assertIn(inventory_path, {row["path"] for row in v5_lock["files"]})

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


if __name__ == "__main__":
    unittest.main()
