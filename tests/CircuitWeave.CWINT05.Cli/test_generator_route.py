"""Linux smoke checks for the root-only C# HLS generator route entrypoint."""
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[2]
ROUTE = ROOT / "tools/linux/run-csharp-hls-generator-route.py"
ROUTE_SPEC = importlib.util.spec_from_file_location("cwhls_generator_route", ROUTE)
ROUTE_MODULE = importlib.util.module_from_spec(ROUTE_SPEC)
ROUTE_SPEC.loader.exec_module(ROUTE_MODULE)
ISSUER = ROOT / "tools/linux/issue-cgroup-v2-host-attestation.py"
ISSUER_SPEC = importlib.util.spec_from_file_location("cwhls_host_budget_issuer", ISSUER)
ISSUER_MODULE = importlib.util.module_from_spec(ISSUER_SPEC)
ISSUER_SPEC.loader.exec_module(ISSUER_MODULE)


class GeneratorRouteSmoke(unittest.TestCase):
    def test_attested_host_budget_accepts_the_delegated_budget_and_refuses_excess(self):
        ISSUER_MODULE.validate_limits(800000, 100000, 12 * 1024**3, 128)
        with self.assertRaisesRegex(RuntimeError, "CPU budget exceeds"):
            ISSUER_MODULE.validate_limits(800001, 100000, 12 * 1024**3, 128)
        with self.assertRaisesRegex(RuntimeError, "memory/pids budget exceeds"):
            ISSUER_MODULE.validate_limits(800000, 100000, 12 * 1024**3 + 1, 128)
        with self.assertRaisesRegex(RuntimeError, "memory/pids budget exceeds"):
            ISSUER_MODULE.validate_limits(800000, 100000, 12 * 1024**3, 129)

    def test_attested_host_budget_requires_parent_capacity(self):
        with tempfile.TemporaryDirectory(prefix="cw-hls-parent-budget-") as temporary:
            parent = Path(temporary)
            (parent / "cpu.max").write_text("400000 100000\n", encoding="ascii")
            (parent / "memory.max").write_text(str(12 * 1024**3), encoding="ascii")
            (parent / "pids.max").write_text("128", encoding="ascii")
            with self.assertRaisesRegex(RuntimeError, "parent slice CPU budget"):
                ISSUER_MODULE.validate_parent_capacity(parent, 800000, 100000, 12 * 1024**3, 128)
            (parent / "cpu.max").write_text("800000 100000\n", encoding="ascii")
            (parent / "memory.max").write_text(str(2 * 1024**3), encoding="ascii")
            with self.assertRaisesRegex(RuntimeError, "parent slice memory budget"):
                ISSUER_MODULE.validate_parent_capacity(parent, 800000, 100000, 12 * 1024**3, 128)
            (parent / "memory.max").write_text(str(12 * 1024**3), encoding="ascii")
            ISSUER_MODULE.validate_parent_capacity(parent, 800000, 100000, 12 * 1024**3, 128)

    def test_help_is_available(self):
        result = subprocess.run([sys.executable, str(ROUTE), "--help"],
                                stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                                text=True, timeout=10, check=False)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("--capture-sha256", result.stdout)
        self.assertIn("--receipt-output", result.stdout)

    def test_analyzer_plan_is_dependency_first_and_includes_root_last(self):
        capture = {"snapshot": {
            "generatorInputs": {"analyzers": [{"path": "root.dll"}]},
            "projectReferences": [{
                "projectId": "parent", "generatorInputs": {"analyzers": [{"path": "parent.dll"}]},
                "projectReferences": [
                    {"projectId": "leaf", "generatorInputs": {"analyzers": [{"path": "leaf.dll"}]},
                     "projectReferences": []},
                    {"projectId": "plain", "projectReferences": []}],
            }]}}
        self.assertEqual(["leaf", "parent", None], ROUTE_MODULE.analyzer_node_plan(capture))

    def test_analyzer_plan_rejects_duplicate_ids_and_oversized_graphs(self):
        duplicate = {"snapshot": {"projectReferences": [
            {"projectId": "same", "generatorInputs": {"analyzers": [{}]}, "projectReferences": []},
            {"projectId": "same", "projectReferences": []}]}}
        with self.assertRaisesRegex(ValueError, "duplicated"):
            ROUTE_MODULE.analyzer_node_plan(duplicate)
        oversized = {"snapshot": {"projectReferences": [
            {"projectId": f"node-{index}", "projectReferences": []} for index in range(65)]}}
        with self.assertRaisesRegex(ValueError, "node bound"):
            ROUTE_MODULE.analyzer_node_plan(oversized)

    def test_route_receipt_requires_a_complete_capture_chain_and_nonpromoted_evidence(self):
        def step(project_id, input_sha, output_sha):
            return {
                "projectId": project_id, "inputCaptureSha256": input_sha,
                "generatorRequestSha256": "1" * 64, "requestDigest": "2" * 64,
                "inputSnapshotSha256": "3" * 64, "manifestSha256": "4" * 64,
                "attestationSha256": "5" * 64, "hostBudgetAttestationSha256": "6" * 64,
                "isolationReceiptSha256": "7" * 64, "generatedSourceCount": 0,
                "zeroOutputObserved": True, "evidence": "StructuralOnly",
                "execution": "NotEstablished", "attachedCaptureSha256": output_sha,
            }
        first = step("leaf", "a" * 64, "b" * 64)
        last = step(None, "b" * 64, "c" * 64)
        self.assertTrue(ROUTE_MODULE.validate_step_chain([first, last], "a" * 64, "c" * 64))
        with self.assertRaisesRegex(ValueError, "broken capture SHA chain"):
            ROUTE_MODULE.validate_step_chain([first, step("parent", "d" * 64, "c" * 64)], "a" * 64, "c" * 64)
        elevated = step("leaf", "a" * 64, "c" * 64)
        elevated["execution"] = "Established"
        with self.assertRaisesRegex(ValueError, "evidence state"):
            ROUTE_MODULE.validate_step_chain([elevated], "a" * 64, "c" * 64)

    @unittest.skipUnless(os.name == "posix" and hasattr(os, "geteuid") and os.geteuid() == 0,
                         "requires root in the qualified Linux host")
    def test_duplicate_project_reference_id_refuses_before_child_processes(self):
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
                "projectReferences": [{"projectId": "ref-one", "projectReferences": []}]}]}}), encoding="utf-8")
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
            self.assertIn("duplicated", refusal["message"])
            self.assertTrue(all(not path.exists() for path in outputs))

            outside = base / "outside-sdk"
            outside.mkdir()
            command[command.index("--generator-runtime-root") + 1] = str(outside)
            result = subprocess.run(command, stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                                    text=True, timeout=15, check=False)
            self.assertEqual(result.returncode, 2, result.stdout + result.stderr)
            refusal = json.loads(result.stderr)
            self.assertEqual(refusal["code"], "CWHLS4001")
            self.assertIn("externally pinned runtime/driver roots", refusal["message"])
            self.assertTrue(all(not path.exists() for path in outputs))


if __name__ == "__main__":
    unittest.main()
