import hashlib
import importlib.util
import io
import json
import os
from pathlib import Path
import struct
import tarfile
import tempfile
import unittest
from unittest import mock


SCRIPT = Path(__file__).resolve().parents[2] / "tools" / "linux" / "acquire-csharp-hls-circt-runtime.py"
SPEC = importlib.util.spec_from_file_location("circt_acquirer", SCRIPT)
acquirer = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(acquirer)


def elf_fixture():
    value = bytearray(64)
    value[:6] = b"\x7fELF\x02\x01"
    struct.pack_into("<H", value, 18, 62)
    return bytes(value)


class CirctAcquirerTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.payload = elf_fixture()
        self.manifest = {"schema": "circuitweave.csharp-hls-circt-runtime-inputs/v1",
                         "source": {"releaseTag": "firtool-test", "sourceCommit": "a" * 40},
                         "asset": {"fileName": "test.tar.gz", "url": "https://invalid/test",
                                   "bytes": 1, "sha256": "0" * 64},
                         "runtime": {"topLevelDirectory": "firtool-test", "executablePath": "bin/firtool",
                                     "executableSha256": hashlib.sha256(self.payload).hexdigest(),
                                     "versionLine": "CIRCT firtool-test"}}

    def archive(self, entries):
        path = self.root / "archive.tar.gz"
        with tarfile.open(path, "w:gz") as tar:
            for name, kind, value in entries:
                info = tarfile.TarInfo(name)
                if kind == "file":
                    info.size = len(value)
                    info.mode = 0o755
                    tar.addfile(info, io.BytesIO(value))
                elif kind == "symlink":
                    info.type = tarfile.SYMTYPE
                    info.linkname = value
                    tar.addfile(info)
                elif kind == "hardlink":
                    info.type = tarfile.LNKTYPE
                    info.linkname = value
                    tar.addfile(info)
                elif kind == "fifo":
                    info.type = tarfile.FIFOTYPE
                    tar.addfile(info)
        return path

    def deb(self, entries):
        data_tar = io.BytesIO()
        with tarfile.open(fileobj=data_tar, mode="w:gz") as tar:
            for name, kind, value in entries:
                info = tarfile.TarInfo(name)
                if kind == "file":
                    info.size = len(value)
                    tar.addfile(info, io.BytesIO(value))
                elif kind == "symlink":
                    info.type = tarfile.SYMTYPE
                    info.linkname = value
                    tar.addfile(info)
                else:
                    info.type = tarfile.FIFOTYPE
                    tar.addfile(info)
        payload = data_tar.getvalue()
        name = b"data.tar.gz/"
        header = (name.ljust(16) + b"0".ljust(12) + b"0".ljust(6) + b"0".ljust(6) +
                  b"100644".ljust(8) + str(len(payload)).encode().ljust(10) + b"`\n")
        path = self.root / "fixture.deb"
        path.write_bytes(b"!<arch>\n" + header + payload + (b"\n" if len(payload) & 1 else b""))
        return path

    def test_extract_and_verify_positive(self):
        arc = self.archive([("firtool-test/bin/firtool", "file", self.payload)])
        dest = self.root / "out"
        dest.mkdir()
        count, total = acquirer.safe_extract(arc, dest, "firtool-test")
        self.assertEqual((count, total), (1, len(self.payload)))
        exe = dest / "firtool-test/bin/firtool"
        self.assertEqual(acquirer.sha256(exe), self.manifest["runtime"]["executableSha256"])
        acquirer.verify_elf(exe)
        with mock.patch.object(acquirer.subprocess, "run", return_value=mock.Mock(stdout="CIRCT firtool-test\n")):
            self.assertEqual(acquirer.verify_runtime(dest / "firtool-test", self.manifest), "CIRCT firtool-test")

    def test_refuses_traversal_and_escaping_symlink(self):
        for entries in [[("firtool-test/../escape", "file", b"x")],
                        [("firtool-test/bin/link", "symlink", "../../../escape")]]:
            arc = self.archive(entries)
            dest = self.root / ("out" + str(len(list(self.root.iterdir()))))
            dest.mkdir()
            with self.assertRaises(ValueError):
                acquirer.safe_extract(arc, dest, "firtool-test")

    def test_refuses_hardlinks_and_special_files(self):
        for kind in ("hardlink", "fifo"):
            arc = self.archive([("firtool-test/item", kind, "firtool-test/other")])
            dest = self.root / kind
            dest.mkdir()
            with self.assertRaises(ValueError):
                acquirer.safe_extract(arc, dest, "firtool-test")

    def test_refuses_hash_version_and_existing_install(self):
        exe = self.root / "firtool"
        exe.write_bytes(b"not elf")
        with self.assertRaises(ValueError):
            acquirer.verify_elf(exe)
        arc = self.archive([("firtool-test/bin/firtool", "file", self.payload)])
        dest = self.root / "out"
        dest.mkdir()
        acquirer.safe_extract(arc, dest, "firtool-test")
        bad = dict(self.manifest)
        bad["runtime"] = dict(self.manifest["runtime"], executableSha256="0" * 64)
        with self.assertRaisesRegex(ValueError, "SHA-256"):
            acquirer.verify_runtime(dest / "firtool-test", bad)
        self.assertEqual(acquirer.main(["--cache-dir", str(self.root / "cache"), "--install-dir", str(dest)]), 2)

    def test_refuses_version_mismatch(self):
        runtime = self.root / "runtime"
        (runtime / "bin").mkdir(parents=True)
        exe = runtime / "bin/firtool"
        exe.write_bytes(self.payload)
        exe.chmod(0o755)
        exe.chmod(0o755)
        with mock.patch.object(acquirer.subprocess, "run", return_value=mock.Mock(stdout="firtool version 1.0\n")):
            with self.assertRaisesRegex(ValueError, "version output"):
                acquirer.verify_runtime(runtime, self.manifest)

    def test_extracts_only_pinned_z3_file_and_rejects_special(self):
        deb = self.deb([("usr/lib/x86_64-linux-gnu/libz3.so.4", "file", b"z3fixture")])
        runtime_lib = self.root / "firtool-1.160.0" / "lib"
        runtime_lib.mkdir(parents=True)
        target = acquirer.extract_z3(deb, runtime_lib, "usr/lib/x86_64-linux-gnu/libz3.so.4")
        self.assertEqual(target.read_bytes(), b"z3fixture")
        with self.assertRaises(FileExistsError):
            acquirer.extract_z3(deb, runtime_lib, "usr/lib/x86_64-linux-gnu/libz3.so.4")
        hostile = self.deb([("usr/lib/x86_64-linux-gnu/libz3.so.4", "fifo", b"")])
        with self.assertRaises(ValueError):
            acquirer.extract_z3(hostile, self.root / "other-libs", "usr/lib/x86_64-linux-gnu/libz3.so.4")

    def test_extracts_hash_pinned_copyright_evidence_with_runtime_library(self):
        copyright_bytes = b"Files: *\\nLicense: Expat\\n"
        deb = self.deb([
            ("usr/lib/x86_64-linux-gnu/libz3.so.4", "file", b"z3fixture"),
            ("usr/share/doc/libz3-4/copyright", "file", copyright_bytes),
        ])
        lib_dir = self.root / "firtool-test" / "lib"
        license_file = self.root / "firtool-test" / "licenses" / "libz3-4.copyright"
        digest = hashlib.sha256(copyright_bytes).hexdigest()
        target = acquirer.extract_z3(deb, lib_dir, "usr/lib/x86_64-linux-gnu/libz3.so.4",
            "usr/share/doc/libz3-4/copyright", license_file, digest, len(copyright_bytes))
        self.assertEqual(target.read_bytes(), b"z3fixture")
        self.assertEqual(license_file.read_bytes(), copyright_bytes)

        bad_license = self.root / "bad" / "copyright"
        with self.assertRaisesRegex(ValueError, "copyright/license evidence size or SHA-256"):
            acquirer.extract_z3(deb, self.root / "bad" / "lib",
                "usr/lib/x86_64-linux-gnu/libz3.so.4", "usr/share/doc/libz3-4/copyright",
                bad_license, "0" * 64, len(copyright_bytes))

        missing = self.deb([("usr/lib/x86_64-linux-gnu/libz3.so.4", "file", b"z3fixture")])
        with self.assertRaisesRegex(ValueError, "omitted pinned copyright/license evidence"):
            acquirer.extract_z3(missing, self.root / "missing" / "lib",
                "usr/lib/x86_64-linux-gnu/libz3.so.4", "usr/share/doc/libz3-4/copyright",
                self.root / "missing" / "copyright", digest, len(copyright_bytes))

    def test_v2_pin_records_exact_noble_package_copyright(self):
        pins = json.loads(acquirer.MANIFEST.read_text(encoding="utf-8"))
        dependency = pins["runtimeDependency"]
        self.assertEqual(pins["schema"], "circuitweave.csharp-hls-circt-runtime-inputs/v2")
        self.assertEqual(dependency["copyrightFilePath"], "usr/share/doc/libz3-4/copyright")
        self.assertEqual(dependency["copyrightBytes"], 2283)
        self.assertEqual(dependency["copyrightSha256"],
                         "807f874c81a0dbce7d4e32b1a4e1ef1e094b9a3fe8579f34e60fda4f2077289c")
        self.assertEqual(dependency["runtimeCopyrightPath"], "licenses/libz3-4.copyright")

    def test_v2_acquisition_receipt_binds_retained_package_copyright(self):
        copyright_bytes = b"Files: *\\nLicense: Expat\\n"
        archive = self.archive([("firtool-test/bin/firtool", "file", self.payload),
                                ("firtool-test/lib/.keep", "file", b"")])
        deb = self.deb([
            ("usr/lib/x86_64-linux-gnu/libz3.so.4", "file", b"z3fixture"),
            ("usr/share/doc/libz3-4/copyright", "file", copyright_bytes),
        ])
        pins = {
            "schema": "circuitweave.csharp-hls-circt-runtime-inputs/v2",
            "source": {"releaseTag": "firtool-test", "sourceCommit": "a" * 40},
            "asset": {"fileName": "test.tar.gz", "url": "https://invalid/test",
                      "bytes": archive.stat().st_size, "sha256": acquirer.sha256(archive)},
            "runtime": {"topLevelDirectory": "firtool-test", "executablePath": "bin/firtool",
                        "executableSha256": hashlib.sha256(self.payload).hexdigest(),
                        "versionLine": "CIRCT firtool-test"},
            "runtimeDependency": {"package": "libz3-4", "version": "test", "filename": "z3.deb",
                "url": "https://invalid/z3.deb", "bytes": deb.stat().st_size,
                "sha256": acquirer.sha256(deb), "runtimeFile": "usr/lib/x86_64-linux-gnu/libz3.so.4",
                "runtimeLibraryDirectory": "lib", "copyrightFilePath": "usr/share/doc/libz3-4/copyright",
                "copyrightBytes": len(copyright_bytes),
                "copyrightSha256": hashlib.sha256(copyright_bytes).hexdigest(),
                "runtimeCopyrightPath": "licenses/libz3-4.copyright",
                "licenseEvidence": "fixture copyright evidence"}
        }
        pins_path = self.root / "pins-v2.json"
        pins_path.write_text(json.dumps(pins), encoding="utf-8")
        install = self.root / "installed-v2"

        def fake_obtain(asset, cache, offline):
            return archive if asset["fileName"] == "test.tar.gz" else deb

        with mock.patch.object(acquirer, "obtain", side_effect=fake_obtain), \
             mock.patch.object(acquirer, "verify_runtime", return_value="CIRCT firtool-test"):
            result = acquirer.main(["--cache-dir", str(self.root / "cache-v2"),
                                    "--install-dir", str(install), "--pins", str(pins_path)])
        self.assertEqual(result, 0)
        receipt = json.loads((install / "acquisition-receipt.json").read_text(encoding="utf-8"))
        self.assertEqual(receipt["schema"], "circuitweave.csharp-hls-circt-runtime-acquisition/v2")
        self.assertEqual(receipt["runtimeDependency"]["copyrightSha256"],
                         hashlib.sha256(copyright_bytes).hexdigest())
        retained = install / "firtool-test/licenses/libz3-4.copyright"
        self.assertEqual(retained.read_bytes(), copyright_bytes)


if __name__ == "__main__":
    unittest.main()
