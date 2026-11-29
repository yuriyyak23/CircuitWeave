import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[2]
SCRIPT = ROOT / "tools/linux/verify-csharp-hls-add-rtl.py"


def sha(data):
    return hashlib.sha256(data).hexdigest()


class IndependentAddRtlVerifierTests(unittest.TestCase):
    def make_publication(self, root):
        snapshot = root / "snapshots" / "sample"
        snapshot.mkdir(parents=True)
        hw_type = {"width": 32, "signedness": "Unsigned", "fourState": False}
        ports = [{"name": "a", "direction": "Input", "type": hw_type, "kind": "Data"},
                 {"name": "b", "direction": "Input", "type": hw_type, "kind": "Data"},
                 {"name": "result", "direction": "Output", "type": hw_type, "kind": "Data"}]
        hwir = {"domain": "CircuitWeave/HWIR/canonical/v1", "schemaVersion": "hwir/v0.1",
                "topModule": "hls_add", "modules": [{"id": "hls_add", "name": "hls_add", "ports": ports,
                "nodes": [{"kind": "op", "id": "n0", "opcode": "add", "operands": ["a", "b"],
                           "resultType": hw_type, "overflow": "Wrap", "faults": "None"},
                          {"kind": "drive", "id": "o0", "outputPort": "result", "value": "n0"}],
                "instances": [], "contract": {"semanticId": "test-add", "kind": "Combinational",
                "ports": ports, "timing": {"latencyCycles": 0, "initiationInterval": 1},
                "reset": None, "memory": None, "overflow": "Wrap", "faults": "None"}}],
                "toolchain": {"backendId": "circt"}}
        hwir_bytes = json.dumps(hwir, separators=(",", ":")).encode()
        (snapshot / "design.hwir.json").write_bytes(hwir_bytes)
        rtl = b"module hls_add(input [31:0] a, input [31:0] b, output [31:0] result); assign result = a + b; endmodule\n"
        (snapshot / "rtl.sv").write_bytes(rtl)
        index = {"schema": "circuitweave.csharp-hls-design-index/v1", "roots": [{
            "rootId": "test-add", "status": "CandidateHwirPublished", "rtlStatus": "CandidateOnly",
            "rtlArtifactId": "rtl-add", "rtlArtifactSha256": sha(rtl),
            "designArtifactId": "design-add", "designArtifactSha256": sha(hwir_bytes),
            "canonicalHwirSha256": sha(hwir_bytes)}]}
        index_bytes = json.dumps(index, separators=(",", ":")).encode()
        (snapshot / "index.json").write_bytes(index_bytes)
        manifest = {"schemaVersion": "cwstudio.project/v1", "artifacts": [
            {"id": "csharp-hls-design-index", "kind": "candidateRunProvenance",
             "relativePath": "snapshots/sample/index.json", "sha256": sha(index_bytes), "byteLength": len(index_bytes)},
            {"id": "design-add", "kind": "hardwareIr", "relativePath": "snapshots/sample/design.hwir.json",
             "sha256": sha(hwir_bytes), "byteLength": len(hwir_bytes)},
            {"id": "rtl-add", "kind": "systemVerilog", "relativePath": "snapshots/sample/rtl.sv",
             "sha256": sha(rtl), "byteLength": len(rtl)}]}
        (root / "studio.project.json").write_text(json.dumps(manifest, separators=(",", ":")), encoding="utf-8")

    def run_verifier(self, publication):
        iverilog = shutil.which("iverilog")
        vvp = shutil.which("vvp")
        return subprocess.run([sys.executable, str(SCRIPT), "--publication", str(publication),
                               "--root-id", "test-add", "--random-vectors", "64",
                               "--iverilog-sha256", sha(Path(iverilog).read_bytes()),
                               "--vvp-sha256", sha(Path(vvp).read_bytes())],
                              capture_output=True, text=True, timeout=30)

    def test_uses_independent_simulation_and_catches_bound_mutant(self):
        if shutil.which("iverilog") is None or shutil.which("vvp") is None:
            self.skipTest("Icarus Verilog/vvp are not installed in this runtime")
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary) / "good"
            self.make_publication(root)
            good = self.run_verifier(root)
            self.assertEqual(good.returncode, 0, good.stderr)
            report = json.loads(good.stdout)
            self.assertEqual(report["status"], "PASS")
            self.assertEqual(report["vectors"], 71)
            self.assertEqual(report["rtlSha256"], sha((root / "snapshots/sample/rtl.sv").read_bytes()))
            repeat = json.loads(self.run_verifier(root).stdout)
            self.assertEqual(report["vectorSetSha256"], repeat["vectorSetSha256"])

            mutant_root = Path(temporary) / "mutant"
            shutil.copytree(root, mutant_root)
            rtl_path = mutant_root / "snapshots/sample/rtl.sv"
            rtl = rtl_path.read_bytes().replace(b"a + b", b"a ^ b")
            rtl_path.write_bytes(rtl)
            manifest_path = mutant_root / "studio.project.json"
            manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
            rtl_row = next(row for row in manifest["artifacts"] if row["id"] == "rtl-add")
            rtl_row["sha256"], rtl_row["byteLength"] = sha(rtl), len(rtl)
            index_path = mutant_root / "snapshots/sample/index.json"
            index = json.loads(index_path.read_text(encoding="utf-8"))
            index["roots"][0]["rtlArtifactSha256"] = sha(rtl)
            index_bytes = json.dumps(index, separators=(",", ":")).encode()
            index_path.write_bytes(index_bytes)
            index_row = next(row for row in manifest["artifacts"] if row["id"] == "csharp-hls-design-index")
            index_row["sha256"], index_row["byteLength"] = sha(index_bytes), len(index_bytes)
            manifest_path.write_text(json.dumps(manifest, separators=(",", ":")), encoding="utf-8")
            bad = self.run_verifier(mutant_root)
            self.assertEqual(bad.returncode, 2)
            self.assertIn("independent RTL simulation mismatch", bad.stderr)

    def test_refuses_tool_pin_mismatch_and_ambiguous_design_semantics(self):
        if shutil.which("iverilog") is None or shutil.which("vvp") is None:
            self.skipTest("Icarus Verilog/vvp are not installed in this runtime")
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary) / "publication"
            self.make_publication(root)
            good_args = [sys.executable, str(SCRIPT), "--publication", str(root), "--root-id", "test-add",
                         "--iverilog-sha256", "0" * 64, "--vvp-sha256", "0" * 64]
            pin_mismatch = subprocess.run(good_args, capture_output=True, text=True, timeout=30)
            self.assertEqual(pin_mismatch.returncode, 2)
            self.assertIn("externally supplied SHA-256 pin", pin_mismatch.stderr)

            # Keep every manifest/artifact digest coherent while changing the operation to one
            # outside this verifier's explicitly supported subset.
            index_path = root / "snapshots/sample/index.json"
            index = json.loads(index_path.read_text(encoding="utf-8"))
            hwir_path = root / "snapshots/sample/design.hwir.json"
            hwir = json.loads(hwir_path.read_text(encoding="utf-8"))
            hwir["modules"][0]["nodes"][0]["opcode"] = "sub"
            hwir_bytes = json.dumps(hwir, separators=(",", ":")).encode()
            hwir_path.write_bytes(hwir_bytes)
            index["roots"][0]["designArtifactSha256"] = sha(hwir_bytes)
            index["roots"][0]["canonicalHwirSha256"] = sha(hwir_bytes)
            index_bytes = json.dumps(index, separators=(",", ":")).encode()
            index_path.write_bytes(index_bytes)
            manifest_path = root / "studio.project.json"
            manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
            next(row for row in manifest["artifacts"] if row["id"] == "design-add").update(
                sha256=sha(hwir_bytes), byteLength=len(hwir_bytes))
            next(row for row in manifest["artifacts"] if row["id"] == "csharp-hls-design-index").update(
                sha256=sha(index_bytes), byteLength=len(index_bytes))
            manifest_path.write_text(json.dumps(manifest, separators=(",", ":")), encoding="utf-8")
            unsupported = self.run_verifier(root)
            self.assertEqual(unsupported.returncode, 2)
            self.assertIn("not one exact unsigned wrap-add", unsupported.stderr)


if __name__ == "__main__":
    unittest.main()
