"""Linux smoke checks for the root-only C# HLS generator route entrypoint."""
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[2]
ROUTE = ROOT / "tools/linux/run-csharp-hls-generator-route.py"


class GeneratorRouteSmoke(unittest.TestCase):
    def test_help_is_available(self):
        result = subprocess.run([sys.executable, str(ROUTE), "--help"],
                                stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                                text=True, timeout=10, check=False)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("--capture-sha256", result.stdout)
        self.assertIn("--receipt-output", result.stdout)

    @unittest.skipUnless(os.name == "posix" and hasattr(os, "geteuid") and os.geteuid() == 0,
                         "requires root in the qualified Linux host")
    def test_analyzer_project_reference_refuses_before_child_processes(self):
        with tempfile.TemporaryDirectory(prefix="cw-hls-route-test-") as temporary:
            base = Path(temporary).resolve()
            os.chmod(base, 0o700)
            runtime = base / "runtime"
            driver = base / "driver"
            wrapper = driver / "tools/linux/run-csharp-hls-generator-observe.py"
            cgroup = base / "cgroup"
            budget = base / "budget"
            work = base / "work"
            generator_runtime = runtime / "capture/dotnet"
            generator_runtime.mkdir(parents=True)
            (driver / "tools/linux").mkdir(parents=True)
            cgroup.mkdir()
            budget.mkdir(mode=0o700)
            work.mkdir(mode=0o700)
            dotnet = generator_runtime / "dotnet"
            cli = driver / "CircuitWeave.Cli.dll"
            bwrap = base / "bwrap"
            signing_key = base / "signing.pem"
            public_key = base / "public.pem"
            for path, data in ((dotnet, b"dotnet"), (cli, b"cli"), (wrapper, b"wrapper"),
                               (bwrap, b"bwrap"), (signing_key, b"private"), (public_key, b"public")):
                path.write_bytes(data)
            capture = base / "capture.json"
            capture.write_text(json.dumps({"snapshot": {"projectReferences": [{
                "projectId": "ref-one", "generatorInputs": {"analyzers": [{"path": "a.dll"}]},
                "projectReferences": []}]}}), encoding="utf-8")
            context = base / "context.json"
            pins = base / "pins.json"
            context.write_bytes(b"{}")
            pins.write_bytes(b"{}")
            outputs = [base / "attached.json", base / "request.json", base / "receipt.json"]

            def digest(path: Path) -> str:
                return hashlib.sha256(path.read_bytes()).hexdigest()

            zero = "0" * 64
            command = [sys.executable, str(ROUTE), "--capture", str(capture),
                "--capture-sha256", digest(capture), "--context", str(context),
                "--host-pins", str(pins), "--host-pins-sha256", digest(pins),
                "--dotnet", str(dotnet), "--generator-runtime-root", str(generator_runtime),
                "--core-cli", str(cli), "--core-cli-sha256", digest(cli),
                "--observer-wrapper", str(wrapper), "--runtime-root", str(runtime),
                "--driver-root", str(driver), "--bwrap", str(bwrap), "--cgroup-root", str(cgroup),
                "--work-root", str(work), "--budget-directory", str(budget),
                "--signing-key", str(signing_key), "--signing-key-id", "test-key",
                "--trusted-public-key", str(public_key), "--trusted-public-key-sha256", digest(public_key),
                "--producer-image-sha256", zero, "--producer-source-snapshot-sha256", zero,
                "--attached-capture-output", str(outputs[0]), "--request-output", str(outputs[1]),
                "--receipt-output", str(outputs[2])]
            result = subprocess.run(command, stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                                    text=True, timeout=15, check=False)
            self.assertEqual(result.returncode, 2, result.stdout + result.stderr)
            refusal = json.loads(result.stderr)
            self.assertEqual(refusal["code"], "CWHLS4001")
            self.assertIn("ProjectReference", refusal["message"])
            self.assertTrue(all(not path.exists() for path in outputs))


if __name__ == "__main__":
    unittest.main()
