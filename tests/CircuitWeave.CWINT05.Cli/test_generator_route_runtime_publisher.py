import hashlib
import importlib.util
import json
from pathlib import Path
import subprocess
import sys
import stat
import tempfile
import unittest


SCRIPT = Path(__file__).resolve().parents[2] / "tools/linux/publish-csharp-hls-generator-route-runtime.py"
SPEC = importlib.util.spec_from_file_location("route_runtime_publisher", SCRIPT)
publisher = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(publisher)


def write(path: Path, data: bytes):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(data)
    return {"path": path.name, "bytes": len(data), "sha256": hashlib.sha256(data).hexdigest()}


class RouteRuntimePublisherTests(unittest.TestCase):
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
                "schema": "circuitweave.csharp-hls-runtime-lock/v1", "rid": "linux-x64",
                "selfContained": True, "sourceHead": "a" * 40, "sourceSnapshotSha256": "b" * 64,
                "fileCount": len(rows), "totalBytes": sum(row["bytes"] for row in rows), "files": rows,
            }), encoding="utf-8")

            mapped, identity, lock_sha, doc = publisher.component_rows(root, lock, "core")

            self.assertEqual([row[0] for row in mapped], [row["path"] for row in rows])
            self.assertEqual(len(mapped), 2)
            self.assertEqual(identity, "b" * 64)
            self.assertEqual(doc["sourceHead"], "a" * 40)
            self.assertEqual(lock_sha, hashlib.sha256(lock.read_bytes()).hexdigest())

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
            core_doc = {"schema": "circuitweave.csharp-hls-runtime-lock/v1", "rid": "linux-x64",
                        "selfContained": True, "sourceHead": "1" * 40, "sourceSnapshotSha256": "a" * 64,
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
            self.assertTrue(files["core/tools/linux/run-csharp-hls-generator-observe.py"]["executable"])
            self.assertFalse(files["core/tools/linux/run-csharp-hls-generator-route.py"]["executable"])

    def test_route_producer_image_identity_matches_studio_contract(self):
        rows = [("CircuitWeave.Cli", Path("apphost"), 7, hashlib.sha256(b"apphost").hexdigest(), False),
                ("CircuitWeave.Cli.dll", Path("managed"), 7, hashlib.sha256(b"managed").hexdigest(), False)]
        inventory = "\n".join(row[0] + "\t" + str(row[2]) + "\t" + row[3] for row in rows)
        expected = hashlib.sha256(("circuitweave-csharp-hls-producer-image/v1\n" + "A" * 64 +
                                   "\n" + inventory + "\n").encode()).hexdigest()
        self.assertEqual(publisher.producer_image_sha256(rows, "a" * 64), expected)

    def test_cli_publishes_v2_lock_and_runtime_as_one_bundle_directory(self):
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
            core_lock.write_text(json.dumps({"schema": "circuitweave.csharp-hls-runtime-lock/v1", "rid": "linux-x64",
                "selfContained": True, "sourceHead": "a" * 40, "sourceSnapshotSha256": "b" * 64,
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
            self.assertEqual(lock["schema"], "circuitweave.studio.csharp-hls-generator-route-runtime-lock/v2")
            self.assertEqual(lock["sourceHead"], "a" * 40)
            self.assertEqual(lock["producerImageSha256"], summary["producerImageSha256"])
            self.assertEqual(lock["components"]["core"]["lockSha256"], hashlib.sha256(core_lock.read_bytes()).hexdigest())
            self.assertFalse((root / "bundle.lock.json").exists())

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
