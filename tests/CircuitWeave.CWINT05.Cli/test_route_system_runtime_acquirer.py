import hashlib
import importlib.util
import io
import json
import os
import tarfile
from pathlib import Path
import tempfile
import unittest
from unittest import mock


SCRIPT = Path(__file__).resolve().parents[2] / "tools/linux/acquire-csharp-hls-route-system-runtime.py"
SPEC = importlib.util.spec_from_file_location("route_system_acquirer", SCRIPT)
acquirer = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(acquirer)


def package_tar(entries):
    output = io.BytesIO()
    with tarfile.open(fileobj=output, mode="w") as archive:
        for entry in entries:
            name, payload, kind = entry[:3]
            info = tarfile.TarInfo(name)
            if len(entry) == 4:
                info.mode = entry[3]
            if kind == "file":
                info.size = len(payload)
                archive.addfile(info, io.BytesIO(payload))
            elif kind == "dir":
                info.type = tarfile.DIRTYPE
                archive.addfile(info)
            elif kind == "symlink":
                info.type = tarfile.SYMTYPE
                info.linkname = payload.decode("utf-8")
                archive.addfile(info)
            elif kind == "hardlink":
                info.type = tarfile.LNKTYPE
                info.linkname = payload.decode("utf-8")
                archive.addfile(info)
    return output.getvalue()


class FakeProcess:
    def __init__(self, payload):
        self.stdout = io.BytesIO(payload)
        self.stderr = io.BytesIO()
        self.returncode = None

    def wait(self, timeout=None):
        self.returncode = 0
        return 0

    def poll(self):
        return self.returncode

    def kill(self):
        self.returncode = -9


class RouteSystemRuntimeAcquirerTests(unittest.TestCase):
    def manifest(self, packages=None):
        package = {"name": "libdemo1", "version": "1.2-3", "architecture": "amd64",
                   "fileName": "libdemo1_1.2-3_amd64.deb", "url": "https://example.invalid/libdemo1.deb",
                   "sha256": "a" * 64}
        return {"schema": acquirer.MANIFEST_SCHEMA, "distribution": "ubuntu", "release": "24.04",
                "architecture": "amd64", "packages": packages or [package]}

    def test_manifest_rejects_unpinned_or_duplicate_identity(self):
        with tempfile.TemporaryDirectory() as temp:
            path = Path(temp) / "manifest.json"
            bad = self.manifest()
            bad["packages"][0]["url"] = "http://example.invalid/libdemo1.deb"
            path.write_text(json.dumps(bad), encoding="utf-8")
            with self.assertRaisesRegex(ValueError, "HTTPS"):
                acquirer.load_manifest(path)
            duplicate = self.manifest()
            duplicate["packages"].append(dict(duplicate["packages"][0], fileName="other.deb"))
            path.write_text(json.dumps(duplicate), encoding="utf-8")
            with self.assertRaisesRegex(ValueError, "duplicate package"):
                acquirer.load_manifest(path)

    def test_source_evidence_result_is_bound_into_receipt_v9(self):
        manifest = self.manifest()
        source = {"sourceEvidenceSha256": "a" * 64, "sourceSnapshotSha256": "b" * 64,
                  "repositorySignerFingerprint": "F6ECB3762474EDA9D21B7022871920D1991BC93C"}
        receipt = acquirer.build_receipt(manifest, json.dumps(manifest).encode(), "dpkg-deb test",
            "c" * 64, 1, 10, [{"name": "libdemo1", "version": "1.2-3", "architecture": "amd64",
            "fileName": "libdemo1_1.2-3_amd64.deb", "archiveSha256": "d" * 64,
            "fileCount": 1, "expandedBytes": 10}], [], source)
        self.assertEqual(acquirer.RECEIPT_SCHEMA_V9, receipt["schema"])
        self.assertEqual(source["sourceEvidenceSha256"], receipt["sourceEvidenceSha256"])
        self.assertEqual(source["sourceSnapshotSha256"], receipt["sourceSnapshotSha256"])
        self.assertEqual(source["repositorySignerFingerprint"], receipt["repositorySignerFingerprint"])
        self.assertEqual(0, receipt["omittedSymlinkCount"])
        self.assertEqual([], receipt["omittedSymlinks"])

    def test_source_evidence_cli_verifier_result_must_bind_manifest_and_all_packages(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            source = root / "evidence.tar.gz"
            source.write_bytes(b"synthetic signed evidence")
            manifest = root / "manifest.json"
            manifest.write_bytes(b"manifest")
            verified = {"status": "Verified", "sourceSnapshotSha256": "b" * 64,
                        "packageManifestSha256": hashlib.sha256(b"manifest").hexdigest(),
                        "packageCount": 1, "repositoryCount": 2, "indexCount": 3}
            with mock.patch.object(acquirer.subprocess, "run", return_value=type("Result", (), {
                    "returncode": 0, "stdout": json.dumps(verified), "stderr": ""})()):
                result = acquirer.verify_source_evidence(source, manifest, verified["packageManifestSha256"], 1)
            self.assertEqual(hashlib.sha256(source.read_bytes()).hexdigest(), result["sourceEvidenceSha256"])
            self.assertEqual("b" * 64, result["sourceSnapshotSha256"])
            verified["packageCount"] = 0
            with mock.patch.object(acquirer.subprocess, "run", return_value=type("Result", (), {
                    "returncode": 0, "stdout": json.dumps(verified), "stderr": ""})()):
                with self.assertRaisesRegex(ValueError, "exact contract"):
                    acquirer.verify_source_evidence(source, manifest, verified["packageManifestSha256"], 1)

    def test_ubuntu_26_04_acquisition_refuses_missing_source_evidence(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            manifest = self.manifest()
            manifest["release"] = "26.04"
            manifest_path = root / "manifest.json"
            manifest_path.write_text(json.dumps(manifest), encoding="utf-8")
            with mock.patch.object(acquirer.sys, "argv", ["acquirer",
                    "--manifest", str(manifest_path), "--cache-dir", str(root / "cache"),
                    "--runtime-dir", str(root / "runtime"), "--receipt", str(root / "receipt.json")]):
                with self.assertRaisesRegex(ValueError, "requires --source-evidence"):
                    acquirer.main()

    def test_offline_cache_requires_exact_archive_digest(self):
        payload = b"pinned deb bytes"
        item = {"fileName": "demo.deb", "sha256": hashlib.sha256(payload).hexdigest()}
        with tempfile.TemporaryDirectory() as temp:
            cache = Path(temp)
            with self.assertRaisesRegex(ValueError, "missing"):
                acquirer.obtain(item, cache, True)
            (cache / "demo.deb").write_bytes(payload)
            self.assertEqual(cache / "demo.deb", acquirer.obtain(item, cache, True))
            (cache / "demo.deb").write_bytes(b"tampered")
            with self.assertRaisesRegex(ValueError, "SHA-256 mismatch"):
                acquirer.obtain(item, cache, True)

    def test_safe_extraction_records_bytes_and_refuses_traversal_and_links(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            good = package_tar([("./usr/bin/demo", b"binary", "file")])
            with mock.patch.object(acquirer.subprocess, "Popen", return_value=FakeProcess(good)):
                count, size = acquirer.safe_extract_package(root / "demo.deb", root / "out", "dpkg-deb",
                                                            set(), [0, 0], [], {"fileCount": 0, "expandedBytes": 0})
            self.assertEqual((1, 6), (count, size))
            self.assertEqual(b"binary", (root / "out/usr/bin/demo").read_bytes())

            for index, hostile in enumerate((
                package_tar([("../escape", b"x", "file")]),
            )):
                target = root / f"hostile-{index}"
                target.mkdir()
                with mock.patch.object(acquirer.subprocess, "Popen", return_value=FakeProcess(hostile)):
                    with self.assertRaises(ValueError):
                        acquirer.safe_extract_package(root / "bad.deb", target, "dpkg-deb", set(), [0, 0], [],
                                                      {"fileCount": 0, "expandedBytes": 0})

    def extract_tar(self, archive_bytes, destination):
        links = []
        package = {"fileCount": 0, "expandedBytes": 0}
        with mock.patch.object(acquirer.subprocess, "Popen", return_value=FakeProcess(archive_bytes)):
            count, expanded = acquirer.safe_extract_package(Path("unused.deb"), destination, "dpkg-deb",
                                                            set(), [0, 0], links, package)
        package["fileCount"] += count
        package["expandedBytes"] += expanded
        return links, package

    def test_internal_file_symlink_is_flattened_and_counted(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp) / "runtime"
            root.mkdir()
            archive = package_tar([
                ("usr/lib/tool", b"ELF-like", "file"),
                ("usr/bin/tool", b"../lib/tool", "symlink"),
            ])
            links, package = self.extract_tar(archive, root)
            original = root / "usr/lib/tool"
            alias = root / "usr/bin/tool"
            original.chmod(0o755)
            totals = [package["fileCount"], package["expandedBytes"]]
            acquirer.materialize_links(root, links, totals)
            self.assertEqual(b"ELF-like", original.read_bytes())
            self.assertEqual(original.read_bytes(), alias.read_bytes())
            self.assertFalse(alias.is_symlink())
            if os.name != "nt":
                self.assertTrue(alias.stat().st_mode & 0o111)
            self.assertEqual((2, 16), (package["fileCount"], package["expandedBytes"]))
            self.assertEqual((2, 16), tuple(totals))

    def test_absolute_root_link_to_second_package_is_flattened_and_counted(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp) / "runtime"
            root.mkdir()
            symlink_package = {"fileCount": 0, "expandedBytes": 0}
            target_package = {"fileCount": 0, "expandedBytes": 0}
            seen = set()
            totals = [0, 0]
            links = []
            with mock.patch.object(acquirer.subprocess, "Popen", return_value=FakeProcess(package_tar([
                    ("usr/bin/mkdir", b"/usr/lib/cargo/bin/coreutils/mkdir", "symlink")]))):
                symlink_count, symlink_bytes = acquirer.safe_extract_package(
                    Path("coreutils-from-uutils.deb"), root, "dpkg-deb", seen, totals, links, symlink_package)
            symlink_package["fileCount"] += symlink_count
            symlink_package["expandedBytes"] += symlink_bytes

            payload = b"\x7fELF fake rust-coreutils mkdir"
            with mock.patch.object(acquirer.subprocess, "Popen", return_value=FakeProcess(package_tar([
                    ("usr/lib/cargo/bin/coreutils/mkdir", payload, "file", 0o755)]))):
                target_count, target_bytes = acquirer.safe_extract_package(
                    Path("rust-coreutils.deb"), root, "dpkg-deb", seen, totals, links, target_package)
            target_package["fileCount"] += target_count
            target_package["expandedBytes"] += target_bytes
            acquirer.materialize_links(root, links, totals)

            target = root / "usr/lib/cargo/bin/coreutils/mkdir"
            alias = root / "usr/bin/mkdir"
            self.assertEqual(payload, alias.read_bytes())
            self.assertEqual(payload, target.read_bytes())
            self.assertFalse(alias.is_symlink())
            if os.name != "nt":
                self.assertTrue(alias.stat().st_mode & 0o111)
            self.assertEqual((1, len(payload)), (symlink_package["fileCount"], symlink_package["expandedBytes"]))
            self.assertEqual((1, len(payload)), (target_package["fileCount"], target_package["expandedBytes"]))
            self.assertEqual((2, 2 * len(payload)), tuple(totals))
            self.assertEqual(2, symlink_package["fileCount"] + target_package["fileCount"])
            self.assertEqual(2 * len(payload), symlink_package["expandedBytes"] + target_package["expandedBytes"])

    def test_symlink_escape_loop_and_directory_targets_are_refused(self):
        hostile_cases = (
            ([ ("usr/bin/escape", b"../../../etc/passwd", "symlink") ], "escapes"),
            ([ ("usr/bin/a", b"b", "symlink"), ("usr/bin/b", b"a", "symlink") ], "loop"),
            ([ ("usr/lib", b"", "dir"), ("usr/bin/lib", b"../lib", "symlink") ], "outside the documentation alias policy"),
        )
        for index, (entries, expected) in enumerate(hostile_cases):
            with self.subTest(index=index), tempfile.TemporaryDirectory() as temp:
                root = Path(temp) / "runtime"
                root.mkdir()
                with self.assertRaisesRegex(ValueError, expected):
                    links, package = self.extract_tar(package_tar(entries), root)
                    acquirer.materialize_links(root, links, [package["fileCount"], package["expandedBytes"]])

    def test_forward_internal_hardlinks_are_flattened_and_counted(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp) / "runtime"
            root.mkdir()
            package = {"fileCount": 0, "expandedBytes": 0}
            links = []
            totals = [0, 0]
            seen = set()
            payload = b"\x7fELF coreutils binary"
            archive = package_tar([
                ("usr/bin/mkdir", b"./usr/bin/coreutils", "hardlink"),
                ("usr/bin/rmdir", b"./usr/bin/coreutils", "hardlink"),
                ("usr/bin/coreutils", payload, "file", 0o755),
            ])
            with mock.patch.object(acquirer.subprocess, "Popen", return_value=FakeProcess(archive)):
                count, expanded = acquirer.safe_extract_package(Path("rust-coreutils.deb"), root, "dpkg-deb",
                                                                  seen, totals, links, package)
            package["fileCount"] += count
            package["expandedBytes"] += expanded
            acquirer.materialize_links(root, links, totals)
            for name in ("mkdir", "rmdir", "coreutils"):
                path = root / "usr/bin" / name
                self.assertEqual(payload, path.read_bytes())
                self.assertFalse(path.is_symlink())
                if os.name != "nt":
                    self.assertTrue(path.stat().st_mode & 0o111)
            self.assertEqual((3, len(payload) * 3), (package["fileCount"], package["expandedBytes"]))
            self.assertEqual((3, len(payload) * 3), tuple(totals))

    def test_hardlink_escape_missing_target_directory_and_loop_are_refused(self):
        cases = (
            ([("usr/bin/escape", b"../../outside", "hardlink")], "escapes"),
            ([("usr/bin/missing", b"./usr/bin/absent", "hardlink")], "missing"),
            ([ ("usr/lib", b"", "dir"), ("usr/bin/lib", b"./usr/lib", "hardlink") ], "outside the documentation alias policy"),
            ([ ("usr/bin/a", b"./usr/bin/b", "hardlink"),
               ("usr/bin/b", b"./usr/bin/a", "hardlink") ], "loop"),
        )
        for index, (entries, expected) in enumerate(cases):
            with self.subTest(index=index), tempfile.TemporaryDirectory() as temp:
                root = Path(temp) / "runtime"
                root.mkdir()
                with self.assertRaisesRegex(ValueError, expected):
                    links, package = self.extract_tar(package_tar(entries), root)
                    acquirer.materialize_links(root, links, [package["fileCount"], package["expandedBytes"]])

    def test_dangling_man_symlink_is_explicitly_omitted_and_uses_receipt_v2(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp) / "runtime"
            root.mkdir()
            package = {"name": "manpages", "version": "1.0", "architecture": "amd64",
                       "fileName": "manpages_1.0_amd64.deb", "archiveSha256": "a" * 64,
                       "fileCount": 0, "expandedBytes": 0}
            links = []
            archive = package_tar([("usr/share/man/man1/demo.1", b"../man7/demo.7", "symlink")])
            with mock.patch.object(acquirer.subprocess, "Popen", return_value=FakeProcess(archive)):
                count, expanded = acquirer.safe_extract_package(Path("manpages.deb"), root, "dpkg-deb",
                                                                 set(), [0, 0], links, package)
            package["fileCount"] += count
            package["expandedBytes"] += expanded
            omissions = acquirer.materialize_links(root, links, [0, 0])
            self.assertEqual([{"path": "usr/share/man/man1/demo.1", "target": "../man7/demo.7",
                               "reason": "dangling-target",
                               "package": {"name": "manpages", "version": "1.0", "architecture": "amd64",
                                           "fileName": "manpages_1.0_amd64.deb", "archiveSha256": "a" * 64}}],
                             omissions)
            manifest = self.manifest()
            manifest_bytes = json.dumps(manifest, separators=(",", ":")).encode()
            v2 = acquirer.build_receipt(manifest, manifest_bytes, "dpkg-deb test", "b" * 64,
                                        0, 0, [package], omissions)
            self.assertEqual(acquirer.RECEIPT_SCHEMA_V2, v2["schema"])
            self.assertEqual(1, v2["omittedDanglingManSymlinkCount"])
            self.assertNotIn("reason", v2["omittedDanglingManSymlinks"][0])
            self.assertFalse((root / "usr/share/man/man1/demo.1").exists())
            v1 = acquirer.build_receipt(manifest, manifest_bytes, "dpkg-deb test", "b" * 64,
                                        0, 0, [package], [])
            self.assertEqual(acquirer.RECEIPT_SCHEMA, v1["schema"])
            self.assertNotIn("omittedDanglingManSymlinks", v1)

    def test_doc_directory_alias_is_explicitly_omitted_with_receipt_v3(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp) / "runtime"
            root.mkdir()
            alias_package = {"name": "libgcc-s1", "version": "16.1", "architecture": "amd64",
                             "fileName": "libgcc-s1.deb", "archiveSha256": "a" * 64,
                             "fileCount": 0, "expandedBytes": 0}
            target_package = {"name": "gcc-16-base", "version": "16.1", "architecture": "amd64",
                              "fileName": "gcc-16-base.deb", "archiveSha256": "b" * 64,
                              "fileCount": 0, "expandedBytes": 0}
            seen, totals, links = set(), [0, 0], []
            with mock.patch.object(acquirer.subprocess, "Popen", return_value=FakeProcess(package_tar([
                    ("usr/share/doc/libgcc-s1", b"/usr/share/doc/gcc-16-base", "symlink")]))):
                count, expanded = acquirer.safe_extract_package(Path("libgcc-s1.deb"), root, "dpkg-deb",
                    seen, totals, links, alias_package)
            alias_package["fileCount"] += count
            alias_package["expandedBytes"] += expanded
            with mock.patch.object(acquirer.subprocess, "Popen", return_value=FakeProcess(package_tar([
                    ("usr/share/doc/gcc-16-base", b"", "dir"),
                    ("usr/share/doc/gcc-16-base/copyright", b"copyright", "file")]))):
                count, expanded = acquirer.safe_extract_package(Path("gcc-16-base.deb"), root, "dpkg-deb",
                    seen, totals, links, target_package)
            target_package["fileCount"] += count
            target_package["expandedBytes"] += expanded
            omissions = acquirer.materialize_links(root, links, totals)
            self.assertEqual("directory-alias", omissions[0]["reason"])
            self.assertEqual("usr/share/doc/libgcc-s1", omissions[0]["path"])
            self.assertEqual("/usr/share/doc/gcc-16-base", omissions[0]["target"])
            self.assertTrue((root / "usr/share/doc/gcc-16-base").is_dir())
            self.assertFalse((root / "usr/share/doc/libgcc-s1").exists())
            tree_sha, rows, total = acquirer.tree_identity(root)
            manifest = self.manifest()
            manifest_bytes = json.dumps(manifest, separators=(",", ":")).encode()
            receipt = acquirer.build_receipt(manifest, manifest_bytes, "dpkg-deb test", tree_sha,
                                              len(rows), total, [alias_package, target_package], omissions)
            self.assertEqual(acquirer.RECEIPT_SCHEMA_V3, receipt["schema"])
            self.assertEqual(1, receipt["omittedSymlinkCount"])
            self.assertEqual("directory-alias", receipt["omittedSymlinks"][0]["reason"])

    def test_doc_directory_alias_refuses_absent_and_outside_targets(self):
        cases = (
            ([ ("usr/share/doc/demo", b"missing", "symlink") ], [], "missing"),
            ([ ("usr/share/doc/demo", b"/usr/lib", "symlink") ], [("usr/lib", b"", "dir")], "outside the documentation alias policy"),
        )
        for index, (links_in, other_entries, expected) in enumerate(cases):
            with self.subTest(index=index), tempfile.TemporaryDirectory() as temp:
                root = Path(temp) / "runtime"
                root.mkdir()
                entries = links_in + other_entries
                package = {"name": "docs", "version": "1", "architecture": "amd64",
                           "fileName": "docs.deb", "archiveSha256": "a" * 64,
                           "fileCount": 0, "expandedBytes": 0}
                links = []
                with mock.patch.object(acquirer.subprocess, "Popen", return_value=FakeProcess(package_tar(entries))):
                    with self.assertRaisesRegex(ValueError, expected):
                        acquirer.safe_extract_package(Path("docs.deb"), root, "dpkg-deb", set(), [0, 0], links, package)
                        acquirer.materialize_links(root, links, [0, 0])

    def test_exact_systemd_modules_config_alias_is_explicit_receipt_v4_omission(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp) / "runtime"
            root.mkdir()
            package = {"name": "systemd", "version": "257.5-1", "architecture": "amd64",
                       "fileName": "systemd_257.5-1_amd64.deb", "archiveSha256": "a" * 64,
                       "fileCount": 0, "expandedBytes": 0}
            archive = package_tar([("etc/modules-load.d/modules.conf", b"../modules", "symlink")])
            links = []
            with mock.patch.object(acquirer.subprocess, "Popen", return_value=FakeProcess(archive)):
                count, expanded = acquirer.safe_extract_package(Path("systemd.deb"), root, "dpkg-deb",
                                                                 set(), [0, 0], links, package)
            package["fileCount"] += count
            package["expandedBytes"] += expanded
            omissions = acquirer.materialize_links(root, links, [0, 0])
            self.assertEqual(["etc/modules-load.d/modules.conf"], [row["path"] for row in omissions])
            self.assertEqual("../modules", omissions[0]["target"])
            self.assertEqual("unowned-system-config-alias", omissions[0]["reason"])
            manifest_package = {"name": package["name"], "version": package["version"],
                                "architecture": package["architecture"], "fileName": package["fileName"],
                                "url": "https://example.invalid/systemd.deb", "sha256": "a" * 64}
            manifest = {"distribution": "ubuntu", "release": "24.04", "architecture": "amd64",
                        "packages": [manifest_package]}
            receipt = acquirer.build_receipt(manifest, b"{}", "dpkg-deb test", "b" * 64,
                0, 0, [package], omissions)
            self.assertEqual(acquirer.RECEIPT_SCHEMA_V4, receipt["schema"])
            self.assertEqual(1, receipt["omittedSymlinkCount"])
            self.assertEqual("systemd", receipt["omittedSymlinks"][0]["package"]["name"])
            self.assertFalse((root / "etc/modules").exists())
            self.assertFalse((root / "etc/modules-load.d/modules.conf").exists())

    def test_systemd_config_alias_omission_refuses_any_near_match(self):
        cases = (
            ("etc/modules-load.d/other.conf", "../modules", "systemd"),
            ("etc/modules-load.d/modules.conf", "../other", "systemd"),
            ("etc/modules-load.d/modules.conf", "../modules", "systemd-extra"),
        )
        for index, (path, target, package_name) in enumerate(cases):
            with self.subTest(index=index), tempfile.TemporaryDirectory() as temp:
                root = Path(temp) / "runtime"
                root.mkdir()
                package = {"name": package_name, "version": "257.5-1", "architecture": "amd64",
                           "fileName": "systemd.deb", "archiveSha256": "a" * 64,
                           "fileCount": 0, "expandedBytes": 0}
                links = []
                archive = package_tar([(path, target.encode(), "symlink")])
                with mock.patch.object(acquirer.subprocess, "Popen", return_value=FakeProcess(archive)):
                    with self.assertRaises(ValueError):
                        acquirer.safe_extract_package(Path("systemd.deb"), root, "dpkg-deb", set(), [0, 0],
                                                      links, package)
                        acquirer.materialize_links(root, links, [0, 0])

    def test_systemd_mask_aliases_emit_exact_v5_omissions(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp) / "runtime"
            root.mkdir()
            package = {"name": "systemd", "version": "257.5-1", "architecture": "amd64",
                       "fileName": "systemd_257.5-1_amd64.deb", "archiveSha256": "a" * 64,
                       "fileCount": 0, "expandedBytes": 0}
            entries = [(path, b"/dev/null", "symlink") for path in sorted(acquirer.SYSTEMD_MASK_ALIASES)]
            links = []
            with mock.patch.object(acquirer.subprocess, "Popen", return_value=FakeProcess(package_tar(entries))):
                count, expanded = acquirer.safe_extract_package(Path("systemd.deb"), root, "dpkg-deb",
                                                                 set(), [0, 0], links, package)
            package["fileCount"] += count
            package["expandedBytes"] += expanded
            omissions = acquirer.materialize_links(root, links, [0, 0])
            manifest_package = {"name": package["name"], "version": package["version"],
                                "architecture": package["architecture"], "fileName": package["fileName"],
                                "url": "https://example.invalid/systemd.deb", "sha256": "a" * 64}
            receipt = acquirer.build_receipt({"distribution": "ubuntu", "release": "24.04",
                "architecture": "amd64", "packages": [manifest_package]}, b"{}", "dpkg-deb test",
                "b" * 64, 0, 0, [package], omissions)
            self.assertEqual(acquirer.RECEIPT_SCHEMA_V5, receipt["schema"])
            self.assertEqual(sorted(acquirer.SYSTEMD_MASK_ALIASES), [row["path"] for row in omissions])
            self.assertTrue(all(row["target"] == "/dev/null" and row["reason"] == "masked-device-alias" and
                                row["package"]["name"] == "systemd" for row in omissions))
            self.assertEqual(5, receipt["omittedSymlinkCount"])

    def test_systemd_mask_aliases_refuse_near_matches(self):
        path = sorted(acquirer.SYSTEMD_MASK_ALIASES)[0]
        for package_name, target, other_path in (("other", "/dev/null", path),
                                                  ("systemd", "/dev/zero", path),
                                                  ("systemd", "/dev/null", "usr/lib/systemd/system/near.service")):
            with self.subTest(package=package_name, target=target, path=other_path), tempfile.TemporaryDirectory() as temp:
                root = Path(temp) / "runtime"
                root.mkdir()
                package = {"name": package_name, "version": "1", "architecture": "amd64",
                           "fileName": "systemd.deb", "archiveSha256": "a" * 64,
                           "fileCount": 0, "expandedBytes": 0}
                links = []
                archive = package_tar([(other_path, target.encode(), "symlink")])
                with mock.patch.object(acquirer.subprocess, "Popen", return_value=FakeProcess(archive)):
                    acquirer.safe_extract_package(Path("systemd.deb"), root, "dpkg-deb", set(), [0, 0], links, package)
                with self.assertRaises(ValueError):
                    acquirer.materialize_links(root, links, [0, 0])

    def test_systemd_user_directory_alias_emits_v6_and_requires_exact_target(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp) / "runtime"
            root.mkdir()
            (root / "etc/systemd/user").mkdir(parents=True)
            package = {"name": "systemd", "version": "257.5-1", "architecture": "amd64",
                       "fileName": "systemd_257.5-1_amd64.deb", "archiveSha256": "a" * 64,
                       "fileCount": 0, "expandedBytes": 0}
            archive = package_tar([("etc/xdg/systemd/user", b"../../systemd/user", "symlink")])
            links = []
            with mock.patch.object(acquirer.subprocess, "Popen", return_value=FakeProcess(archive)):
                acquirer.safe_extract_package(Path("systemd.deb"), root, "dpkg-deb", set(), [0, 0], links, package)
            omissions = acquirer.materialize_links(root, links, [0, 0])
            self.assertEqual("systemd-user-directory-alias", omissions[0]["reason"])
            manifest_package = {"name": package["name"], "version": package["version"],
                                "architecture": package["architecture"], "fileName": package["fileName"],
                                "url": "https://example.invalid/systemd.deb", "sha256": "a" * 64}
            receipt = acquirer.build_receipt({"distribution": "ubuntu", "release": "24.04",
                "architecture": "amd64", "packages": [manifest_package]}, b"{}", "dpkg-deb test",
                "b" * 64, 0, 0, [package], omissions)
            self.assertEqual(acquirer.RECEIPT_SCHEMA_V6, receipt["schema"])
            self.assertEqual("etc/xdg/systemd/user", omissions[0]["path"])
            self.assertEqual("../../systemd/user", omissions[0]["target"])

        cases = (("etc/xdg/systemd/user", "../../systemd/other", "systemd", "directory"),
                 ("etc/xdg/systemd/user", "../../systemd/user", "systemd-extra", "directory"),
                 ("etc/xdg/systemd/other", "../../systemd/user", "systemd", "directory"),
                 ("etc/xdg/systemd/user", "../../systemd/user", "systemd", "file"))
        for path, target, package_name, target_kind in cases:
            with self.subTest(path=path, target=target, package=package_name, target_kind=target_kind), \
                    tempfile.TemporaryDirectory() as temp:
                root = Path(temp) / "runtime"
                root.mkdir()
                target_path = root / "etc/systemd/user"
                if target_kind == "directory":
                    target_path.mkdir(parents=True)
                else:
                    target_path.parent.mkdir(parents=True)
                    target_path.write_bytes(b"file")
                package = {"name": package_name, "version": "1", "architecture": "amd64",
                           "fileName": "systemd.deb", "archiveSha256": "a" * 64,
                           "fileCount": 0, "expandedBytes": 0}
                links = []
                archive = package_tar([(path, target.encode(), "symlink")])
                with mock.patch.object(acquirer.subprocess, "Popen", return_value=FakeProcess(archive)):
                    acquirer.safe_extract_package(Path("systemd.deb"), root, "dpkg-deb", set(), [0, 0], links, package)
                with self.assertRaises(ValueError):
                    acquirer.materialize_links(root, links, [0, 0])

    def test_systemd_environment_alias_emits_v7_and_requires_exact_unowned_target(self):
        path = "usr/lib/environment.d/99-environment.conf"
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp) / "runtime"
            root.mkdir()
            package = {"name": "systemd", "version": "257.5-1", "architecture": "amd64",
                       "fileName": "systemd_257.5-1_amd64.deb", "archiveSha256": "a" * 64,
                       "fileCount": 0, "expandedBytes": 0}
            archive = package_tar([(path, b"/etc/environment", "symlink")])
            links = []
            with mock.patch.object(acquirer.subprocess, "Popen", return_value=FakeProcess(archive)):
                acquirer.safe_extract_package(Path("systemd.deb"), root, "dpkg-deb", set(), [0, 0], links, package)
            omissions = acquirer.materialize_links(root, links, [0, 0])
            self.assertEqual("unowned-system-config-alias", omissions[0]["reason"])
            manifest_package = {"name": package["name"], "version": package["version"],
                                "architecture": package["architecture"], "fileName": package["fileName"],
                                "url": "https://example.invalid/systemd.deb", "sha256": "a" * 64}
            receipt = acquirer.build_receipt({"distribution": "ubuntu", "release": "24.04",
                "architecture": "amd64", "packages": [manifest_package]}, b"{}", "dpkg-deb test",
                "b" * 64, 0, 0, [package], omissions)
            self.assertEqual(acquirer.RECEIPT_SCHEMA_V7, receipt["schema"])
            self.assertEqual("/etc/environment", receipt["omittedSymlinks"][0]["target"])
            self.assertEqual("systemd", receipt["omittedSymlinks"][0]["package"]["name"])

        for row_path, target, package_name in (("usr/lib/environment.d/99-environment.conf", "/etc/other", "systemd"),
                                                ("usr/lib/environment.d/other.conf", "/etc/environment", "systemd"),
                                                ("usr/lib/environment.d/99-environment.conf", "/etc/environment", "other")):
            with self.subTest(path=row_path, target=target, package=package_name), tempfile.TemporaryDirectory() as temp:
                root = Path(temp) / "runtime"
                root.mkdir()
                package = {"name": package_name, "version": "1", "architecture": "amd64",
                           "fileName": "systemd.deb", "archiveSha256": "a" * 64,
                           "fileCount": 0, "expandedBytes": 0}
                links = []
                archive = package_tar([(row_path, target.encode(), "symlink")])
                with mock.patch.object(acquirer.subprocess, "Popen", return_value=FakeProcess(archive)):
                    acquirer.safe_extract_package(Path("systemd.deb"), root, "dpkg-deb", set(), [0, 0], links, package)
                with self.assertRaises(ValueError):
                    acquirer.materialize_links(root, links, [0, 0])

        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp) / "runtime"
            (root / "etc").mkdir(parents=True)
            (root / "etc/environment").write_bytes(b"machine-owned")
            package = {"name": "systemd", "version": "1", "architecture": "amd64",
                       "fileName": "systemd.deb", "archiveSha256": "a" * 64,
                       "fileCount": 0, "expandedBytes": 0}
            links = [{"path": path, "target": "etc/environment", "rawTarget": "/etc/environment",
                      "kind": "symlink", "package": package}]
            with self.assertRaises(ValueError):
                acquirer.materialize_links(root, links, [0, 0])

    def test_documentation_regular_file_symlink_is_flattened_without_omission(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp) / "runtime"
            root.mkdir()
            package = {"name": "systemd", "version": "257.5-1", "architecture": "amd64",
                       "fileName": "systemd_257.5-1_amd64.deb", "archiveSha256": "a" * 64,
                       "fileCount": 0, "expandedBytes": 0}
            payload = b"signed debian changelog gzip bytes"
            entries = [("usr/share/doc/libsystemd-shared/NEWS.Debian.gz", payload, "file"),
                       ("usr/share/doc/systemd/NEWS.Debian.gz", b"../libsystemd-shared/NEWS.Debian.gz", "symlink")]
            links = []
            with mock.patch.object(acquirer.subprocess, "Popen", return_value=FakeProcess(package_tar(entries))):
                count, expanded = acquirer.safe_extract_package(Path("systemd.deb"), root, "dpkg-deb",
                                                                 set(), [0, 0], links, package)
            package["fileCount"] += count
            package["expandedBytes"] += expanded
            totals = [count, expanded]
            omissions = acquirer.materialize_links(root, links, totals)
            self.assertEqual([], omissions)
            alias = root / "usr/share/doc/systemd/NEWS.Debian.gz"
            self.assertTrue(alias.is_file())
            self.assertFalse(alias.is_symlink())
            self.assertEqual(payload, alias.read_bytes())
            self.assertEqual(2, totals[0])
            self.assertEqual(len(payload) * 2, totals[1])
            self.assertEqual(2, package["fileCount"])
            self.assertEqual(len(payload) * 2, package["expandedBytes"])

    def test_gnu_coreutils_locale_catalog_aliases_emit_bounded_v8_omissions(self):
        locales = ("en", "fr", "pt_BR", "zh_CN", "zh_TW")
        entries = [(f"usr/share/locale/{locale}/LC_TIME/coreutils.mo",
                    b"../LC_MESSAGES/coreutils.mo", "symlink") for locale in locales]
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp) / "runtime"
            root.mkdir()
            package = {"name": "gnu-coreutils", "version": "9.5-1", "architecture": "amd64",
                       "fileName": "gnu-coreutils_9.5-1_amd64.deb", "archiveSha256": "c" * 64,
                       "fileCount": 0, "expandedBytes": 0}
            links = []
            with mock.patch.object(acquirer.subprocess, "Popen", return_value=FakeProcess(package_tar(entries))):
                acquirer.safe_extract_package(Path("gnu-coreutils.deb"), root, "dpkg-deb", set(), [0, 0], links, package)
            omissions = acquirer.materialize_links(root, links, [0, 0])
            self.assertEqual(5, len(omissions))
            self.assertTrue(all(row["reason"] == "locale-catalog-alias" and
                                row["target"] == "../LC_MESSAGES/coreutils.mo" and
                                row["package"]["name"] == "gnu-coreutils" for row in omissions))
            manifest_package = {"name": package["name"], "version": package["version"],
                                "architecture": package["architecture"], "fileName": package["fileName"],
                                "url": "https://example.invalid/coreutils.deb", "sha256": "c" * 64}
            receipt = acquirer.build_receipt({"distribution": "ubuntu", "release": "24.04",
                "architecture": "amd64", "packages": [manifest_package]}, b"{}", "dpkg-deb test",
                "d" * 64, 0, 0, [package], omissions)
            self.assertEqual(acquirer.RECEIPT_SCHEMA_V8, receipt["schema"])
            self.assertEqual(5, receipt["omittedSymlinkCount"])

        for path, target, package_name in (
                ("usr/share/locale/en/LC_TIME/other.mo", "../LC_MESSAGES/coreutils.mo", "gnu-coreutils"),
                ("usr/share/locale/en_US/LC_TIME/coreutils.mo", "../LC_MESSAGES/coreutils.mo", "gnu-coreutils"),
                ("usr/share/locale/en/LC_TIME/coreutils.mo", "../LC_MESSAGES/other.mo", "gnu-coreutils"),
                ("usr/share/locale/en/LC_TIME/coreutils.mo", "../LC_MESSAGES/coreutils.mo", "coreutils")):
            with self.subTest(path=path, target=target, package=package_name), tempfile.TemporaryDirectory() as temp:
                root = Path(temp) / "runtime"
                root.mkdir()
                package_row = {"name": package_name, "version": "1", "architecture": "amd64",
                               "fileName": "coreutils.deb", "archiveSha256": "c" * 64,
                               "fileCount": 0, "expandedBytes": 0}
                links = []
                archive = package_tar([(path, target.encode(), "symlink")])
                with mock.patch.object(acquirer.subprocess, "Popen", return_value=FakeProcess(archive)):
                    acquirer.safe_extract_package(Path("coreutils.deb"), root, "dpkg-deb", set(), [0, 0], links, package_row)
                with self.assertRaises(ValueError):
                    acquirer.materialize_links(root, links, [0, 0])

        locales_over_bound = [chr(97 + index // 26) + chr(97 + index % 26) for index in range(65)]
        overbound_entries = [(f"usr/share/locale/{locale}/LC_TIME/coreutils.mo",
                              b"../LC_MESSAGES/coreutils.mo", "symlink") for locale in locales_over_bound]
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp) / "runtime"
            root.mkdir()
            links = []
            package_row = {"name": "gnu-coreutils", "version": "1", "architecture": "amd64",
                           "fileName": "coreutils.deb", "archiveSha256": "c" * 64,
                           "fileCount": 0, "expandedBytes": 0}
            with mock.patch.object(acquirer.subprocess, "Popen", return_value=FakeProcess(package_tar(overbound_entries))):
                acquirer.safe_extract_package(Path("coreutils.deb"), root, "dpkg-deb", set(), [0, 0], links, package_row)
            with self.assertRaisesRegex(ValueError, "locale catalog link count"):
                acquirer.materialize_links(root, links, [0, 0])

    def test_exact_systemd_modules_config_alias_is_explicit_receipt_v4_omission(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp) / "runtime"
            root.mkdir()
            package = {"name": "systemd", "version": "257.5-1", "architecture": "amd64",
                       "fileName": "systemd_257.5-1_amd64.deb", "archiveSha256": "a" * 64,
                       "fileCount": 0, "expandedBytes": 0}
            archive = package_tar([("etc/modules-load.d/modules.conf", b"../modules", "symlink")])
            links = []
            with mock.patch.object(acquirer.subprocess, "Popen", return_value=FakeProcess(archive)):
                count, expanded = acquirer.safe_extract_package(Path("systemd.deb"), root, "dpkg-deb",
                                                                 set(), [0, 0], links, package)
            package["fileCount"] += count
            package["expandedBytes"] += expanded
            omissions = acquirer.materialize_links(root, links, [0, 0])
            self.assertEqual(["etc/modules-load.d/modules.conf"], [row["path"] for row in omissions])
            self.assertEqual("../modules", omissions[0]["target"])
            self.assertEqual("unowned-system-config-alias", omissions[0]["reason"])
            manifest_package = {"name": package["name"], "version": package["version"],
                                "architecture": package["architecture"], "fileName": package["fileName"],
                                "url": "https://example.invalid/systemd.deb", "sha256": "a" * 64}
            manifest = {"distribution": "ubuntu", "release": "24.04", "architecture": "amd64",
                        "packages": [manifest_package]}
            receipt = acquirer.build_receipt(manifest, b"{}", "dpkg-deb test", "b" * 64,
                0, 0, [package], omissions)
            self.assertEqual(acquirer.RECEIPT_SCHEMA_V4, receipt["schema"])
            self.assertEqual(1, receipt["omittedSymlinkCount"])
            self.assertEqual("systemd", receipt["omittedSymlinks"][0]["package"]["name"])
            self.assertFalse((root / "etc/modules").exists())
            self.assertFalse((root / "etc/modules-load.d/modules.conf").exists())

    def test_systemd_config_alias_omission_refuses_any_near_match(self):
        cases = (
            ("etc/modules-load.d/other.conf", "../modules", "systemd"),
            ("etc/modules-load.d/modules.conf", "../other", "systemd"),
            ("etc/modules-load.d/modules.conf", "../modules", "systemd-extra"),
        )
        for index, (path, target, package_name) in enumerate(cases):
            with self.subTest(index=index), tempfile.TemporaryDirectory() as temp:
                root = Path(temp) / "runtime"
                root.mkdir()
                package = {"name": package_name, "version": "257.5-1", "architecture": "amd64",
                           "fileName": "systemd.deb", "archiveSha256": "a" * 64,
                           "fileCount": 0, "expandedBytes": 0}
                links = []
                archive = package_tar([(path, target.encode(), "symlink")])
                with mock.patch.object(acquirer.subprocess, "Popen", return_value=FakeProcess(archive)):
                    with self.assertRaises(DanglingLinkTargetError if False else ValueError):
                        acquirer.safe_extract_package(Path("systemd.deb"), root, "dpkg-deb", set(), [0, 0],
                                                      links, package)
                        acquirer.materialize_links(root, links, [0, 0])

    def test_dangling_links_outside_man_and_man_directory_targets_are_refused(self):
        cases = (
            ([ ("usr/bin/tool", b"missing", "symlink") ], "missing"),
            ([ ("usr/share/man/tool", b"..", "symlink"), ("usr/share", b"", "dir") ], "outside the documentation alias policy"),
        )
        for index, (entries, expected) in enumerate(cases):
            with self.subTest(index=index), tempfile.TemporaryDirectory() as temp:
                root = Path(temp) / "runtime"
                root.mkdir()
                package = {"name": "demo", "version": "1.0", "architecture": "amd64",
                           "fileName": "demo.deb", "archiveSha256": "a" * 64,
                           "fileCount": 0, "expandedBytes": 0}
                links = []
                with mock.patch.object(acquirer.subprocess, "Popen",
                                       return_value=FakeProcess(package_tar(entries))):
                    with self.assertRaisesRegex(ValueError, expected):
                        acquirer.safe_extract_package(Path("demo.deb"), root, "dpkg-deb", set(), [0, 0],
                                                      links, package)
                        acquirer.materialize_links(root, links, [0, 0])

    def test_publish_rolls_back_runtime_if_receipt_publish_fails(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            stage = root / "stage"
            stage.mkdir()
            (stage / "file").write_bytes(b"x")
            runtime = root / "runtime"
            receipt_temp = root / "receipt.tmp"
            receipt_bytes = b'{"schema":"test"}\n'
            receipt_temp.write_bytes(receipt_bytes)
            receipt = root / "receipt.json"
            with mock.patch.object(acquirer.os, "link", side_effect=OSError("simulated receipt publication failure")):
                with self.assertRaises(OSError):
                    acquirer.publish(stage, runtime, receipt_temp, receipt, receipt_bytes)
            self.assertFalse(runtime.exists())
            self.assertFalse(receipt.exists())

    def test_embedded_receipt_is_atomic_authoritative_copy(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            stage = root / "stage"
            stage.mkdir()
            (stage / "tool").write_bytes(b"tool")
            runtime = root / "runtime"
            receipt_bytes = b'{"schema":"test","treeSha256":"abc"}\n'
            receipt_temp = root / "receipt.tmp"
            receipt_temp.write_bytes(receipt_bytes)
            external_receipt = root / "receipt.json"
            acquirer.publish(stage, runtime, receipt_temp, external_receipt, receipt_bytes)
            embedded = runtime / acquirer.RECEIPT_FILENAME
            self.assertEqual(receipt_bytes, embedded.read_bytes())
            self.assertEqual(receipt_bytes, external_receipt.read_bytes())

    def test_publish_refuses_reserved_path_collision(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            stage = root / "stage"
            stage.mkdir()
            reserved = stage / acquirer.RECEIPT_FILENAME
            reserved.write_bytes(b"package-owned")
            receipt_bytes = b"{}\n"
            receipt_temp = root / "receipt.tmp"
            receipt_temp.write_bytes(receipt_bytes)
            runtime = root / "runtime"
            with self.assertRaisesRegex(ValueError, "collides"):
                acquirer.publish(stage, runtime, receipt_temp, root / "receipt.json", receipt_bytes)
            self.assertFalse(runtime.exists())
            self.assertEqual(b"package-owned", reserved.read_bytes())

    def test_publish_refuses_preexisting_empty_destination(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            stage = root / "stage"
            stage.mkdir()
            (stage / "tool").write_bytes(b"tool")
            runtime = root / "runtime"
            runtime.mkdir()
            receipt_bytes = b"{}\n"
            receipt_temp = root / "receipt.tmp"
            receipt_temp.write_bytes(receipt_bytes)
            external_receipt = root / "receipt.json"
            with self.assertRaises(OSError):
                acquirer.publish(stage, runtime, receipt_temp, external_receipt, receipt_bytes)
            self.assertTrue(runtime.is_dir())
            self.assertEqual([], list(runtime.iterdir()))
            self.assertTrue(stage.is_dir())
            self.assertFalse(external_receipt.exists())


if __name__ == "__main__":
    unittest.main()
