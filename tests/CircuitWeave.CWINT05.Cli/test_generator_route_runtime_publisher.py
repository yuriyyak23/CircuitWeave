import hashlib
import importlib.util
import json
from pathlib import Path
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
                "selfContained": True, "sourceSnapshotSha256": "b" * 64,
                "fileCount": len(rows), "totalBytes": sum(row["bytes"] for row in rows), "files": rows,
            }), encoding="utf-8")

            mapped, identity = publisher.component_rows(root, lock, "core")

            self.assertEqual([row[0] for row in mapped], [row["path"] for row in rows])
            self.assertEqual(len(mapped), 2)
            self.assertEqual(identity, "b" * 64)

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
                        "selfContained": True, "sourceSnapshotSha256": "a" * 64,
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
            capture_doc = {"schema": "circuitweave.csharp-hls-capture-runtime-lock/v2", "rid": "linux-x64",
                           "sdkVersion": "11.0.100", "fileCount": len(capture_rows),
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
