import importlib.util
from pathlib import Path
import tempfile
import unittest
from unittest import mock


SCRIPT = Path(__file__).resolve().parents[2] / "tools/linux/stage-csharp-hls-route-python.py"
SPEC = importlib.util.spec_from_file_location("route_python_stager", SCRIPT)
stager = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(stager)


class RoutePythonStagerTests(unittest.TestCase):
    def test_stages_sources_and_extensions_without_generated_bytecode(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            python = root / "python3"
            python.write_bytes(b"\x7fELF\x02\x01test-python")
            stdlib = root / "python3.14"
            (stdlib / "encodings" / "__pycache__").mkdir(parents=True)
            (stdlib / "lib-dynload").mkdir(parents=True)
            (stdlib / "os.py").write_bytes(b"source module\n")
            (stdlib / "encodings" / "__init__.py").write_bytes(b"package source\n")
            (stdlib / "os.pyc").write_bytes(b"root cache")
            (stdlib / "encodings" / "__pycache__" / "__init__.cpython-314.pyc").write_bytes(b"package cache")
            (stdlib / "encodings" / "legacy.pyo").write_bytes(b"legacy cache")
            (stdlib / "lib-dynload" / "_ssl.cpython-314-x86_64-linux-gnu.so").write_bytes(b"extension")
            output = root / "bundle"

            # Exercise the CLI contract without making paths relative to the process cwd.
            with mock.patch("sys.argv", [
                str(SCRIPT), "--python-executable", str(python), "--stdlib-root", str(stdlib),
                "--bundle-dir", str(output),
            ]):
                self.assertEqual(0, stager.main())

            staged_stdlib = output / "usr/lib/python3.14"
            self.assertEqual(b"source module\n", (staged_stdlib / "os.py").read_bytes())
            self.assertEqual(b"package source\n", (staged_stdlib / "encodings/__init__.py").read_bytes())
            self.assertEqual(b"extension", (staged_stdlib / "lib-dynload/_ssl.cpython-314-x86_64-linux-gnu.so").read_bytes())
            self.assertFalse((staged_stdlib / "os.pyc").exists())
            self.assertFalse((staged_stdlib / "encodings/__pycache__").exists())
            self.assertFalse((staged_stdlib / "encodings/legacy.pyo").exists())

    def test_refuses_existing_destination_and_preserves_it(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            python = root / "python3"
            python.write_bytes(b"\x7fELF\x02\x01test-python")
            stdlib = root / "python3.14"
            stdlib.mkdir()
            (stdlib / "os.py").write_bytes(b"source\n")
            output = root / "bundle"
            output.mkdir()
            marker = output / "preserve"
            marker.write_bytes(b"existing\n")
            with mock.patch("sys.argv", [
                str(SCRIPT), "--python-executable", str(python), "--stdlib-root", str(stdlib),
                "--bundle-dir", str(output),
            ]):
                self.assertEqual(2, stager.main())
            self.assertEqual(b"existing\n", marker.read_bytes())


if __name__ == "__main__":
    unittest.main()
