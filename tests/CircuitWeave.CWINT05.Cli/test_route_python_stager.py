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
    @staticmethod
    def elf64(machine=62, elf_class=2):
        header = bytearray(64)
        header[:16] = b"\x7fELF" + bytes((elf_class, 1, 1, 0, 0)) + bytes(7)
        header[16:18] = (3).to_bytes(2, "little")
        header[18:20] = machine.to_bytes(2, "little")
        header[20:24] = (1).to_bytes(4, "little")
        header[52:54] = (64).to_bytes(2, "little")
        return bytes(header)

    def test_stages_sources_and_extensions_without_generated_bytecode(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            python = root / "python3"
            python.write_bytes(self.elf64())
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
            python.write_bytes(self.elf64())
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

    def test_refuses_non_x86_64_or_non_elf64_interpreter_before_staging(self):
        for header in (self.elf64(machine=183), self.elf64(elf_class=1), b"\x7fELF\x02\x01truncated"):
            with self.subTest(header=header[:20]), tempfile.TemporaryDirectory() as temp:
                root = Path(temp)
                python = root / "python3"
                python.write_bytes(header)
                stdlib = root / "python3.14"
                stdlib.mkdir()
                (stdlib / "os.py").write_bytes(b"source\n")
                output = root / "bundle"
                with mock.patch("sys.argv", [
                    str(SCRIPT), "--python-executable", str(python), "--stdlib-root", str(stdlib),
                    "--bundle-dir", str(output),
                ]):
                    self.assertEqual(2, stager.main())
                self.assertFalse(output.exists())


if __name__ == "__main__":
    unittest.main()
