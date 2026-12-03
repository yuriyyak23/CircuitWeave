import hashlib
import base64
import importlib.util
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[2]
SCRIPT = ROOT / "tools/linux/verify-csharp-hls-add-rtl.py"
SPEC = importlib.util.spec_from_file_location("independent_rtl_verifier", SCRIPT)
VERIFIER = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(VERIFIER)


def sha(data):
    return hashlib.sha256(data).hexdigest()


class IndependentAddRtlVerifierTests(unittest.TestCase):
    def get_low_hwir(self):
        signed32 = {"width": 32, "signedness": "Signed", "fourState": False}
        signed8 = {"width": 8, "signedness": "Signed", "fourState": False}
        unsigned8 = {"width": 8, "signedness": "Unsigned", "fourState": False}
        ports = [{"name": "value", "direction": "Input", "type": signed32, "kind": "Data"},
                 {"name": "result", "direction": "Output", "type": unsigned8, "kind": "Data"}]
        return {"domain": "CircuitWeave/HWIR/canonical/v1", "schemaVersion": "hwir/v0.1",
            "topModule": "hls_get_low", "toolchain": {"backendId": "circt"},
            "modules": [{"id": "hls_get_low", "name": "hls_get_low", "ports": ports,
                "instances": [], "contract": {"semanticId": "get-low-i32-u8", "kind": "Combinational",
                    "ports": ports, "timing": {"latencyCycles": 0, "initiationInterval": 1},
                    "reset": None, "memory": None, "overflow": "Wrap", "faults": "None"},
                "nodes": [{"kind": "const", "id": "mask", "type": signed32,
                           "bitPattern": "00000000000000000000000011111111"},
                          {"kind": "op", "id": "masked", "opcode": "and", "operands": ["value", "mask"],
                           "resultType": signed32, "overflow": "Wrap", "faults": "None"},
                          {"kind": "op", "id": "low", "opcode": "trunc", "operands": ["masked"],
                           "resultType": signed8, "overflow": "Wrap", "faults": "None"},
                          {"kind": "op", "id": "cast", "opcode": "bitcast", "operands": ["low"],
                           "resultType": unsigned8, "overflow": "Wrap", "faults": "None"},
                          {"kind": "drive", "id": "out_driver", "outputPort": "result", "value": "cast"}]}]}

    def test_get_low_profile_accepts_exact_cone_and_rejects_mutated_or_stale_graph(self):
        profile = VERIFIER.get_low_profile(self.get_low_hwir())
        self.assertEqual(profile["width"], 32)
        self.assertEqual(profile["outputValueNodeId"], "cast")
        good_rtl = (b"module hls_get_low(\n  input [31:0] value,\n  output [7:0] result\n);\n"
                    b"  assign result = value[7:0];\nendmodule\n")
        binding = VERIFIER.get_low_rtl_binding(good_rtl, "hls_get_low", "value")
        self.assertEqual(binding["inputs"][0]["signedness"], "unsigned")
        for mutant in (good_rtl.replace(b"value[7:0]", b"value[6:0]"),
                       good_rtl.replace(b"output [7:0] result", b"output [7:0] result,\n  output [7:0] result"),
                       good_rtl.replace(b"hls_get_low", b"stale_module")):
            with self.assertRaises(ValueError):
                VERIFIER.get_low_rtl_binding(mutant, "hls_get_low", "value")
        stale = self.get_low_hwir()
        stale["modules"][0]["nodes"][-1]["value"] = "missing"
        with self.assertRaisesRegex(ValueError, "result must be driven"):
            VERIFIER.get_low_profile(stale)

    def replace_artifact(self, root, artifact_id, data):
        manifest_path = root / "studio.project.json"
        manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
        item = next(row for row in manifest["artifacts"] if row["id"] == artifact_id)
        path = root / item["relativePath"]
        path.write_bytes(data)
        item.update(sha256=sha(data), byteLength=len(data))
        manifest_path.write_text(json.dumps(manifest, separators=(",", ":")), encoding="utf-8")
        return manifest

    def make_exact_publication(self, root):
        self.make_publication(root, "v2", atomic_receipt=True)
        self.rewrite_receipt(root, lambda receipt: receipt.update(
            schema="circuitweave.csharp-hls-atomic-receipt/v3"))
        snapshot = root / "snapshots/sample"
        source_text = "public static uint Add(uint a, uint b) => a + b;"
        source_bytes = source_text.encode("utf-8")
        source_sha = sha(source_bytes)
        source_span_sha = sha(source_bytes)
        identity = "1" * 64
        add_start = len("public static uint Add(uint a, uint b) => ".encode("utf-16-le")) // 2
        add_text = "a + b"
        add_length = len(add_text.encode("utf-16-le")) // 2
        add_sha = sha(add_text.encode("utf-8"))
        source_column = add_start + 1
        hwir = json.loads((snapshot / "design.hwir.json").read_bytes())
        hwir["modules"][0]["origin"] = {"path": "sample.cs", "spanStart": 0,
            "spanLength": len(source_text), "identityDigest": identity, "line": 1, "column": 1}
        hwir["modules"][0]["nodes"][0]["origin"] = {"path": "sample.cs", "spanStart": add_start,
            "spanLength": add_length, "identityDigest": identity, "line": 1, "column": source_column}
        hwir["modules"][0]["nodes"][1]["origin"] = {"path": "sample.cs", "spanStart": 0,
            "spanLength": len(source_text), "identityDigest": identity, "line": 1, "column": 1}
        hwir_bytes = json.dumps(hwir, separators=(",", ":")).encode()
        self.replace_artifact(root, "design-add", hwir_bytes)

        rtl_text = ("module hls_add( // sample.cs:1:1\n"
                    "  input [31:0] a,\n"
                    "  input [31:0] b,\n"
                    "  output [31:0] result\n"
                    ");\n"
                    f"  assign result = a + b; // sample.cs:1:{{1,{source_column}}}\n"
                    "endmodule\n")
        rtl_bytes = rtl_text.encode()
        self.replace_artifact(root, "rtl-add", rtl_bytes)
        rtl_line = 4
        rtl_column = rtl_text.splitlines()[rtl_line - 1].index("result") + 1

        source_inventory = {"schema": "circuitweave.source-coverage-index/v1", "capturedSourceFiles": [
            {"path": "C:\\fixture\\sample.cs", "relativePath": "sample.cs",
             "sha256": source_sha, "length": len(source_bytes)}]}
        captured_sources = {"schema": "circuitweave.captured-sources/v1",
            "inventorySha256": "9" * 64, "files": [
                {"path": "C:\\fixture\\sample.cs", "bytes": base64.b64encode(source_bytes).decode("ascii")} ]}
        source_inventory_bytes = json.dumps(source_inventory, separators=(",", ":")).encode()
        captured_sources["inventorySha256"] = sha(source_inventory_bytes)
        captured_sources_bytes = json.dumps(captured_sources, separators=(",", ":")).encode()
        self.replace_artifact(root, "source-inventory", source_inventory_bytes)
        self.replace_artifact(root, "captured-sources", captured_sources_bytes)

        module_id = "hls_add"
        root_mapping = {"sourcePath": "sample.cs", "sourceSha256": source_sha,
            "sourceSpanStart": 0, "sourceSpanLength": len(source_text),
            "sourceSpanSha256": source_span_sha, "sourceLine": 1, "sourceColumn": 1,
            "sourceSymbol": "Fixture.Add", "sourceIdentitySha256": identity, "sourceRole": "Primary",
            "canonicalHwirSha256": sha(hwir_bytes)}
        module_mapping = dict(root_mapping, hwirElementKind="module", hwirElementId=module_id)
        drive_mapping = dict(root_mapping, hwirElementKind="node", hwirElementId="hls_add:o0")
        add_mapping = {"sourcePath": "sample.cs", "sourceSha256": source_sha,
            "sourceSpanStart": add_start, "sourceSpanLength": add_length, "sourceSpanSha256": add_sha,
            "sourceLine": 1, "sourceColumn": source_column, "sourceSymbol": "Fixture.Add",
            "sourceIdentitySha256": identity, "sourceRole": "Primary", "hwirElementKind": "node",
            "hwirElementId": "hls_add:n0", "canonicalHwirSha256": sha(hwir_bytes)}
        index_path = snapshot / "index.json"
        index = json.loads(index_path.read_bytes())
        index["schema"] = "circuitweave.csharp-hls-design-index/v3"
        index_root = index["roots"][0]
        index_root.update({"symbolIdentitySha256": identity, "sourcePath": "sample.cs",
            "sourceSha256": source_sha, "declarationStart": 0, "declarationLength": len(source_text),
            "moduleName": module_id, "designArtifactId": "design-add",
            "designArtifactSha256": sha(hwir_bytes), "canonicalHwirSha256": sha(hwir_bytes),
            "rtlMapping": "ExactLocationCandidate", "rtlArtifactId": "rtl-add",
            "rtlArtifactSha256": sha(rtl_bytes), "sourceHwirMappingStatus": "Partial",
            "sourceHwirMappings": [add_mapping, module_mapping, drive_mapping],
            "sourceHwirMappingsOmitted": 0})
        index_bytes = json.dumps(index, separators=(",", ":")).encode()
        self.replace_artifact(root, "csharp-hls-design-index", index_bytes)

        location_map = json.loads((snapshot / "rtl-location-map.json").read_bytes())
        location = location_map["roots"][0]
        location.update({"status": "ExactLocationCandidate", "reason": None,
            "symbolIdentitySha256": identity, "sourcePath": "sample.cs", "sourceSha256": source_sha,
            "sourceSpanStart": 0, "sourceSpanLength": len(source_text),
            "sourceSpanSha256": source_span_sha, "sourceLine": 1, "sourceColumn": 1,
            "hwirArtifactId": "design-add", "canonicalHwirSha256": sha(hwir_bytes),
            "hwirOutputNodeId": "hls_add:o0", "rtlArtifactId": "rtl-add",
            "rtlArtifactSha256": sha(rtl_bytes), "rtlModule": "hls_add", "rtlSignal": "result",
            "rtlLine": rtl_line, "rtlColumn": rtl_column})
        location_map_bytes = json.dumps(location_map, separators=(",", ":")).encode()
        manifest = self.replace_artifact(root, "csharp-hls-rtl-location-map", location_map_bytes)

        receipt_path = snapshot / "atomic-receipt.json"
        receipt = json.loads(receipt_path.read_bytes())
        for artifact_id in ("source-inventory", "captured-sources", "source-classification",
                            "csharp-hls-design-index", "design-add", "rtl-add", "csharp-hls-rtl-location-map"):
            artifact = next(item for item in manifest["artifacts"] if item["id"] == artifact_id)
            pin_name = {"source-inventory": "sourceInventory", "captured-sources": "capturedSources",
                "source-classification": "sourceClassification", "csharp-hls-design-index": "designIndex",
                "design-add": "hwir", "rtl-add": "rtl", "csharp-hls-rtl-location-map": "rtlLocationMap"}[artifact_id]
            receipt[pin_name] = {"artifactId": artifact_id, "sha256": artifact["sha256"]}
        receipt["rtlMapping"] = "ExactLocationCandidate"
        receipt["canonicalHwirSha256"] = sha(hwir_bytes)
        receipt_bytes = json.dumps(receipt, separators=(",", ":")).encode()
        (snapshot / "atomic-receipt.json").write_bytes(receipt_bytes)
        receipt_artifact = next(item for item in manifest["artifacts"] if item["id"] == "csharp-hls-atomic-receipt")
        receipt_artifact.update(sha256=sha(receipt_bytes), byteLength=len(receipt_bytes))
        (root / "studio.project.json").write_text(json.dumps(manifest, separators=(",", ":")), encoding="utf-8")

    def make_publication(self, root, index_schema="v1", atomic_receipt=False):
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
        index_root = {
            "rootId": "test-add", "status": "CandidateHwirPublished", "rtlStatus": "CandidateOnly",
            "rtlArtifactId": "rtl-add", "rtlArtifactSha256": sha(rtl),
            "designArtifactId": "design-add", "designArtifactSha256": sha(hwir_bytes),
            "canonicalHwirSha256": sha(hwir_bytes)}
        if index_schema == "v2":
            index_root.update({"code": "CWHLS0000", "message": "candidate", "symbolIdentitySha256": "1" * 64,
                               "sourcePath": "sample.cs", "sourceSha256": "2" * 64,
                               "declarationStart": 0, "declarationLength": 1, "moduleName": "hls_add",
                               "validatorDigest": "3" * 64, "rtlMapping": "Unmapped", "rtlCode": "CWHLS2100",
                               "rtlMessage": "Unmapped", "diagnostics": [], "diagnosticsTruncated": False,
                               "sourceHwirMappingStatus": "Unmapped", "sourceHwirMappings": [],
                               "sourceHwirMappingsOmitted": 0})
            index = {"schema": "circuitweave.csharp-hls-design-index/v2", "snapshotSha256": "4" * 64,
                     "companionSha256": "5" * 64, "defaultRootId": "test-add", "sourceOffsetUnit": "utf16",
                     "roots": [index_root]}
        else:
            index = {"schema": "circuitweave.csharp-hls-design-index/" + index_schema, "roots": [index_root]}
        index_bytes = json.dumps(index, separators=(",", ":")).encode()
        (snapshot / "index.json").write_bytes(index_bytes)
        manifest = {"schemaVersion": "cwstudio.project/v1", "artifacts": [
            {"id": "csharp-hls-design-index", "kind": "candidateRunProvenance",
             "relativePath": "snapshots/sample/index.json", "sha256": sha(index_bytes), "byteLength": len(index_bytes)},
            {"id": "design-add", "kind": "hardwareIr", "relativePath": "snapshots/sample/design.hwir.json",
             "sha256": sha(hwir_bytes), "byteLength": len(hwir_bytes)},
            {"id": "rtl-add", "kind": "systemVerilog", "relativePath": "snapshots/sample/rtl.sv",
             "sha256": sha(rtl), "byteLength": len(rtl)}]}
        if atomic_receipt:
            pins = {}
            index_doc = json.loads(index_bytes)
            map_fields = ["rootId", "status", "reason", "symbolIdentitySha256", "sourcePath", "sourceSha256",
                          "sourceSpanStart", "sourceSpanLength", "sourceSpanSha256", "sourceLine", "sourceColumn",
                          "hwirArtifactId", "canonicalHwirSha256", "hwirOutputNodeId", "rtlArtifactId",
                          "rtlArtifactSha256", "rtlModule", "rtlSignal", "rtlLine", "rtlColumn"]
            map_root = {field: None for field in map_fields}
            map_root.update(rootId="test-add", status="Unmapped", reason="No exact RTL location established")
            location_map = {"schema": "circuitweave.csharp-hls-rtl-location-map/v1",
                "snapshotSha256": index_doc["snapshotSha256"], "companionSha256": index_doc["companionSha256"],
                "roots": [map_root]}
            location_map_bytes = json.dumps(location_map, separators=(",", ":")).encode()
            for artifact_id, data, kind, filename in (
                    ("source-inventory", b"{}", "sourceInventory", "source-inventory.json"),
                    ("captured-sources", b"{}", "capturedSources", "captured-sources.json"),
                    ("source-classification", b"{}", "candidateRunProvenance", "source-classification.json"),
                    ("csharp-hls-rtl-location-map", location_map_bytes,
                     "candidateRunProvenance", "rtl-location-map.json")):
                path = snapshot / filename
                path.write_bytes(data)
                digest = sha(data)
                manifest["artifacts"].append({"id": artifact_id, "kind": kind,
                    "relativePath": f"snapshots/sample/{filename}", "sha256": digest, "byteLength": len(data)})
                pins[artifact_id] = {"artifactId": artifact_id, "sha256": digest}
            receipt = {"schema": "circuitweave.csharp-hls-atomic-receipt/v2", "status": "CandidateOnly",
                "verificationStatus": "NotRun", "requestSha256": "6" * 64, "captureSha256": None,
                "producerImageSha256": "7" * 64, "producerSourceSnapshotSha256": "8" * 64,
                "snapshotSha256": index_doc["snapshotSha256"], "companionSha256": index_doc["companionSha256"],
                "sourceInventory": pins["source-inventory"], "capturedSources": pins["captured-sources"],
                "sourceClassification": pins["source-classification"], "rootId": "test-add",
                "canonicalHwirSha256": sha(hwir_bytes),
                "hwir": {"artifactId": "design-add", "sha256": sha(hwir_bytes)},
                "designIndex": {"artifactId": "csharp-hls-design-index", "sha256": sha(index_bytes)},
                "rtlStatus": "CandidateOnly", "rtlMapping": "Unmapped",
                "rtl": {"artifactId": "rtl-add", "sha256": sha(rtl)},
                "rtlLocationMap": pins["csharp-hls-rtl-location-map"]}
            receipt_bytes = json.dumps(receipt, separators=(",", ":")).encode()
            (snapshot / "atomic-receipt.json").write_bytes(receipt_bytes)
            manifest["artifacts"].append({"id": "csharp-hls-atomic-receipt", "kind": "candidateRunProvenance",
                "relativePath": "snapshots/sample/atomic-receipt.json", "sha256": sha(receipt_bytes),
                "byteLength": len(receipt_bytes)})
        (root / "studio.project.json").write_text(json.dumps(manifest, separators=(",", ":")), encoding="utf-8")

    def rewrite_receipt(self, root, update):
        manifest_path = root / "studio.project.json"
        manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
        receipt_row = next(row for row in manifest["artifacts"] if row["id"] == "csharp-hls-atomic-receipt")
        receipt_path = root / receipt_row["relativePath"]
        receipt = json.loads(receipt_path.read_text(encoding="utf-8"))
        update(receipt)
        data = json.dumps(receipt, separators=(",", ":")).encode()
        receipt_path.write_bytes(data)
        receipt_row.update(sha256=sha(data), byteLength=len(data))
        manifest_path.write_text(json.dumps(manifest, separators=(",", ":")), encoding="utf-8")

    def rewrite_location_map(self, root, update):
        manifest_path = root / "studio.project.json"
        manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
        map_row = next(row for row in manifest["artifacts"] if row["id"] == "csharp-hls-rtl-location-map")
        map_path = root / map_row["relativePath"]
        location_map = json.loads(map_path.read_text(encoding="utf-8"))
        update(location_map)
        data = json.dumps(location_map, separators=(",", ":")).encode()
        map_path.write_bytes(data)
        map_row.update(sha256=sha(data), byteLength=len(data))
        manifest_path.write_text(json.dumps(manifest, separators=(",", ":")), encoding="utf-8")
        self.rewrite_receipt(root, lambda receipt: receipt["rtlLocationMap"].update(sha256=sha(data)))

    def rebind_exact_publication(self, root):
        snapshot = root / "snapshots/sample"
        hwir_path = snapshot / "design.hwir.json"
        rtl_path = snapshot / "rtl.sv"
        index_path = snapshot / "index.json"
        map_path = snapshot / "rtl-location-map.json"
        hwir_bytes, rtl_bytes = hwir_path.read_bytes(), rtl_path.read_bytes()
        index = json.loads(index_path.read_bytes())
        index["roots"][0].update(designArtifactSha256=sha(hwir_bytes), canonicalHwirSha256=sha(hwir_bytes),
            rtlArtifactSha256=sha(rtl_bytes))
        index_bytes = json.dumps(index, separators=(",", ":")).encode()
        index_path.write_bytes(index_bytes)
        location_map = json.loads(map_path.read_bytes())
        location_map["roots"][0].update(canonicalHwirSha256=sha(hwir_bytes), rtlArtifactSha256=sha(rtl_bytes))
        map_bytes = json.dumps(location_map, separators=(",", ":")).encode()
        map_path.write_bytes(map_bytes)
        manifest_path = root / "studio.project.json"
        manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
        values = {"design-add": hwir_bytes, "rtl-add": rtl_bytes,
                  "csharp-hls-design-index": index_bytes, "csharp-hls-rtl-location-map": map_bytes}
        for artifact_id, data in values.items():
            item = next(row for row in manifest["artifacts"] if row["id"] == artifact_id)
            item.update(sha256=sha(data), byteLength=len(data))
        receipt_path = snapshot / "atomic-receipt.json"
        receipt = json.loads(receipt_path.read_bytes())
        for artifact_id, pin_name in (("design-add", "hwir"), ("rtl-add", "rtl"),
                                      ("csharp-hls-design-index", "designIndex"),
                                      ("csharp-hls-rtl-location-map", "rtlLocationMap")):
            item = next(row for row in manifest["artifacts"] if row["id"] == artifact_id)
            receipt[pin_name] = {"artifactId": artifact_id, "sha256": item["sha256"]}
        receipt["canonicalHwirSha256"] = sha(hwir_bytes)
        receipt_bytes = json.dumps(receipt, separators=(",", ":")).encode()
        receipt_path.write_bytes(receipt_bytes)
        item = next(row for row in manifest["artifacts"] if row["id"] == "csharp-hls-atomic-receipt")
        item.update(sha256=sha(receipt_bytes), byteLength=len(receipt_bytes))
        manifest_path.write_text(json.dumps(manifest, separators=(",", ":")), encoding="utf-8")

    def test_exact_location_is_rederived_and_ambiguous_or_rebound_claims_refuse(self):
        if shutil.which("iverilog") is None or shutil.which("vvp") is None:
            self.skipTest("Icarus Verilog/vvp are not installed in this runtime")
        with tempfile.TemporaryDirectory() as temporary:
            base = Path(temporary)
            positive = base / "positive"
            self.make_exact_publication(positive)
            accepted = self.run_verifier(positive)
            self.assertEqual(accepted.returncode, 0, accepted.stderr)
            self.assertEqual(json.loads(accepted.stdout)["status"], "PASS")

            cases = (
                ("source-span", lambda root: self.rewrite_location_map(root,
                    lambda doc: doc["roots"][0].update(sourceSpanSha256="0" * 64)),
                    "source span digest or UTF-16 position"),
                ("wrong-output-node", lambda root: self.rewrite_location_map(root,
                    lambda doc: doc["roots"][0].update(hwirOutputNodeId="hls_add:n0")),
                    "one HWIR output drive"),
                ("missing-module-origin", lambda root: (root / "snapshots/sample/rtl.sv").write_bytes(
                    (root / "snapshots/sample/rtl.sv").read_bytes().replace(b"sample.cs:1:1", b"missing.cs:1:1", 1)),
                    "module source location"),
                ("ambiguous-output-port", lambda root: (root / "snapshots/sample/rtl.sv").write_bytes(
                    (root / "snapshots/sample/rtl.sv").read_bytes().replace(
                        b"  output [31:0] result", b"  output [31:0] result,\n  output [31:0] result", 1)),
                    "output port or assignment is missing or ambiguous"),
                ("ambiguous-assignment", lambda root: (root / "snapshots/sample/rtl.sv").write_bytes(
                    (root / "snapshots/sample/rtl.sv").read_bytes().replace(
                        b"endmodule", b"  assign result = a + b; // sample.cs:1:{1,44}\nendmodule", 1)),
                    "output port or assignment is missing or ambiguous"))
            for name, mutate, reason in cases:
                with self.subTest(case=name):
                    candidate = base / name
                    shutil.copytree(positive, candidate)
                    mutate(candidate)
                    self.rebind_exact_publication(candidate)
                    refused = self.run_verifier(candidate)
                    self.assertEqual(refused.returncode, 2, refused.stdout)
                    self.assertIn(reason, refused.stderr)

    def test_rederives_exact_location_from_retained_real_publication_when_requested(self):
        if shutil.which("iverilog") is None or shutil.which("vvp") is None:
            self.skipTest("Icarus Verilog/vvp are not installed in this runtime")
        real_publication = os.environ.get("CWINT05_REAL_PUBLICATION")
        if not real_publication or not Path(real_publication).is_dir():
            self.skipTest("set CWINT05_REAL_PUBLICATION to a retained Core publication to exercise live bytes")
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary) / "real-publication-exact-candidate"
            shutil.copytree(real_publication, root)
            manifest_path = root / "studio.project.json"
            manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
            artifacts = {row["id"]: row for row in manifest["artifacts"]}

            def read_artifact(artifact_id):
                return root / artifacts[artifact_id]["relativePath"]

            index_path = read_artifact("csharp-hls-design-index")
            index = json.loads(index_path.read_bytes())
            indexed = next(row for row in index["roots"] if row["rootId"] == "hls-smoke-add")
            mappings = indexed["sourceHwirMappings"]
            module_mapping = next(row for row in mappings if row["hwirElementKind"] == "module")
            output_mapping = next(row for row in mappings if row["hwirElementKind"] == "node" and
                                  row["hwirElementId"].endswith(":out_driver") and
                                  row["sourceSpanStart"] == indexed["declarationStart"])
            rtl_path = read_artifact(indexed["rtlArtifactId"])
            rtl_lines = rtl_path.read_text(encoding="utf-8").splitlines()
            output_locations = [(number, line.index("result") + 1) for number, line in enumerate(rtl_lines, 1)
                                if "output" in line and "result" in line]
            self.assertEqual(len(output_locations), 1)
            (rtl_line, rtl_column) = output_locations[0]
            hwir_sha = indexed["canonicalHwirSha256"]
            rtl_sha = indexed["rtlArtifactSha256"]
            map_path = read_artifact("csharp-hls-rtl-location-map")
            location_map = json.loads(map_path.read_bytes())
            location = next(row for row in location_map["roots"] if row["rootId"] == "hls-smoke-add")
            location.update({"status": "ExactLocationCandidate", "reason": None,
                "symbolIdentitySha256": indexed["symbolIdentitySha256"],
                "sourcePath": indexed["sourcePath"], "sourceSha256": indexed["sourceSha256"],
                "sourceSpanStart": indexed["declarationStart"],
                "sourceSpanLength": indexed["declarationLength"],
                "sourceSpanSha256": module_mapping["sourceSpanSha256"],
                "sourceLine": module_mapping["sourceLine"], "sourceColumn": module_mapping["sourceColumn"],
                "hwirArtifactId": indexed["designArtifactId"], "canonicalHwirSha256": hwir_sha,
                "hwirOutputNodeId": output_mapping["hwirElementId"],
                "rtlArtifactId": indexed["rtlArtifactId"], "rtlArtifactSha256": rtl_sha,
                "rtlModule": indexed["moduleName"], "rtlSignal": "result",
                "rtlLine": rtl_line, "rtlColumn": rtl_column})
            indexed["rtlMapping"] = "ExactLocationCandidate"
            index_bytes = json.dumps(index, separators=(",", ":")).encode()
            index_path.write_bytes(index_bytes)
            location_map_bytes = json.dumps(location_map, separators=(",", ":")).encode()
            map_path.write_bytes(location_map_bytes)
            for artifact_id, data in (("csharp-hls-design-index", index_bytes),
                                      ("csharp-hls-rtl-location-map", location_map_bytes)):
                artifacts[artifact_id].update(sha256=sha(data), byteLength=len(data))
            receipt_path = read_artifact("csharp-hls-atomic-receipt")
            receipt = json.loads(receipt_path.read_bytes())
            receipt["rtlMapping"] = "ExactLocationCandidate"
            receipt["designIndex"]["sha256"] = artifacts["csharp-hls-design-index"]["sha256"]
            receipt["rtlLocationMap"]["sha256"] = artifacts["csharp-hls-rtl-location-map"]["sha256"]
            receipt_bytes = json.dumps(receipt, separators=(",", ":")).encode()
            receipt_path.write_bytes(receipt_bytes)
            artifacts["csharp-hls-atomic-receipt"].update(sha256=sha(receipt_bytes), byteLength=len(receipt_bytes))
            manifest_path.write_text(json.dumps(manifest, separators=(",", ":")), encoding="utf-8")
            result = self.run_verifier(root, "hls-smoke-add")
            self.assertEqual(result.returncode, 0, result.stderr)
            self.assertEqual(json.loads(result.stdout)["status"], "PASS")

    def run_verifier(self, publication, root_id="test-add"):
        iverilog = shutil.which("iverilog")
        vvp = shutil.which("vvp")
        return subprocess.run([sys.executable, str(SCRIPT), "--publication", str(publication),
                               "--root-id", root_id, "--random-vectors", "64",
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
            self.assertEqual(report["scope"],
                "legacy-manifest-bound-independent-RTL-check-for-bounded-unsigned-wrap-add-profile")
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

    def test_compiles_the_pinned_rtl_bytes_after_publication_file_changes(self):
        if shutil.which("iverilog") is None or shutil.which("vvp") is None:
            self.skipTest("Icarus Verilog/vvp are not installed in this runtime")
        with tempfile.TemporaryDirectory() as temporary:
            temp = Path(temporary)
            root = temp / "publication"
            self.make_publication(root)
            rtl_path = root / "snapshots/sample/rtl.sv"
            pinned_bytes = rtl_path.read_bytes()
            replacement_bytes = pinned_bytes.replace(b"a + b", b"a ^ b")
            self.assertNotEqual(pinned_bytes, replacement_bytes)

            real_iverilog = shutil.which("iverilog")
            wrapper_dir = temp / "bin"
            wrapper_dir.mkdir()
            wrapper = wrapper_dir / "iverilog"
            wrapper.write_text(
                "#!/usr/bin/env python3\n"
                "import os, sys\n"
                "from pathlib import Path\n"
                "if '-V' not in sys.argv[1:]:\n"
                "    Path(os.environ['CW_PUBLICATION_RTL']).write_bytes("
                "Path(os.environ['CW_REPLACEMENT_RTL']).read_bytes())\n"
                "real = os.environ['CW_REAL_IVERILOG']\n"
                "os.execv(real, [real, *sys.argv[1:]])\n",
                encoding="utf-8")
            wrapper.chmod(0o755)
            replacement = temp / "replacement.sv"
            replacement.write_bytes(replacement_bytes)
            env = os.environ.copy()
            env["PATH"] = str(wrapper_dir) + os.pathsep + env.get("PATH", "")
            env["CW_REAL_IVERILOG"] = real_iverilog
            env["CW_PUBLICATION_RTL"] = str(rtl_path)
            env["CW_REPLACEMENT_RTL"] = str(replacement)

            result = subprocess.run(
                [sys.executable, str(SCRIPT), "--publication", str(root), "--root-id", "test-add",
                 "--random-vectors", "64", "--iverilog-sha256", sha(wrapper.read_bytes()),
                 "--vvp-sha256", sha(Path(shutil.which("vvp")).read_bytes())],
                capture_output=True, text=True, timeout=30, env=env)
            self.assertEqual(result.returncode, 0, result.stderr)
            report = json.loads(result.stdout)
            self.assertEqual(report["rtlSha256"], sha(pinned_bytes))
            self.assertEqual(rtl_path.read_bytes(), replacement_bytes)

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
            self.assertIn("one exact unsigned wrap-add", unsupported.stderr)

    def test_accepts_schema_v2_design_index_with_manifest_bound_artifacts(self):
        if shutil.which("iverilog") is None or shutil.which("vvp") is None:
            self.skipTest("Icarus Verilog/vvp are not installed in this runtime")
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary) / "publication-v2"
            self.make_publication(root, "v2")
            result = self.run_verifier(root)
            self.assertEqual(result.returncode, 0, result.stderr)
            report = json.loads(result.stdout)
            self.assertEqual(report["status"], "PASS")
            self.assertEqual(report["vectors"], 71)

            index_path = root / "snapshots/sample/index.json"
            index = json.loads(index_path.read_text(encoding="utf-8"))
            index["roots"][0]["rtlStatus"] = "NotRun"
            index["roots"][0]["rtlArtifactId"] = None
            index["roots"][0]["rtlArtifactSha256"] = None
            index_bytes = json.dumps(index, separators=(",", ":")).encode()
            index_path.write_bytes(index_bytes)
            manifest_path = root / "studio.project.json"
            manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
            next(row for row in manifest["artifacts"] if row["id"] == "csharp-hls-design-index").update(
                sha256=sha(index_bytes), byteLength=len(index_bytes))
            manifest_path.write_text(json.dumps(manifest, separators=(",", ":")), encoding="utf-8")
            refused = self.run_verifier(root)
            self.assertEqual(refused.returncode, 2)
            self.assertIn("selected root does not bind", refused.stderr)

    def test_atomic_receipt_v4_checks_candidate_and_refuses_exact_claim(self):
        if shutil.which("iverilog") is None or shutil.which("vvp") is None:
            self.skipTest("Icarus Verilog/vvp are not installed in this runtime")
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary) / "publication-v4-receipt"
            self.make_publication(root, "v2", atomic_receipt=True)
            self.rewrite_receipt(root, lambda receipt: receipt.update(
                schema="circuitweave.csharp-hls-atomic-receipt/v4"))
            result = self.run_verifier(root)
            self.assertEqual(result.returncode, 0, result.stderr)
            report = json.loads(result.stdout)
            self.assertEqual(report["scope"],
                "independent-RTL-check-for-bounded-unsigned-wrap-add-profile-with-atomic-receipt-v4")
            self.assertEqual(report["atomicReceipt"]["requestSha256"], "6" * 64)
            self.rewrite_receipt(root, lambda receipt: receipt.update(rtlMapping="ExactLocationCandidate"))
            refused = self.run_verifier(root)
            self.assertEqual(refused.returncode, 2)
            self.assertIn("atomic receipt does not bind the selected candidate root and status", refused.stderr)

    def test_atomic_receipt_v2_binds_checked_root_and_producer_identity(self):
        if shutil.which("iverilog") is None or shutil.which("vvp") is None:
            self.skipTest("Icarus Verilog/vvp are not installed in this runtime")
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary) / "publication-v2-receipt"
            self.make_publication(root, "v2", atomic_receipt=True)
            result = self.run_verifier(root)
            self.assertEqual(result.returncode, 0, result.stderr)
            report = json.loads(result.stdout)
            self.assertEqual(report["scope"],
                "independent-RTL-check-for-bounded-unsigned-wrap-add-profile-with-atomic-receipt-v2")
            self.assertEqual(report["atomicReceipt"]["requestSha256"], "6" * 64)
            self.assertEqual(report["atomicReceipt"]["producerImageSha256"], "7" * 64)

            mismatches = (
                lambda receipt: receipt.update(rootId="other-root"),
                lambda receipt: receipt["rtl"].update(sha256="b" * 64),
                lambda receipt: receipt["rtlLocationMap"].update(sha256="c" * 64),
            )
            for update in mismatches:
                refused_root = Path(temporary) / ("refused-" + str(mismatches.index(update)))
                self.make_publication(refused_root, "v2", atomic_receipt=True)
                self.rewrite_receipt(refused_root, update)
                refused = self.run_verifier(refused_root)
                self.assertEqual(refused.returncode, 2)
                self.assertIn("atomic receipt", refused.stderr)

            map_mutations = (
                lambda location_map: location_map.update(snapshotSha256="d" * 64),
                lambda location_map: location_map.update(roots=[]),
                lambda location_map: location_map["roots"].append(
                    {**location_map["roots"][0], "rootId": "extra-root"}),
                lambda location_map: location_map["roots"][0].update(status="ExactLocationCandidate"),
            )
            for index, update in enumerate(map_mutations):
                refused_root = Path(temporary) / f"refused-map-{index}"
                self.make_publication(refused_root, "v2", atomic_receipt=True)
                self.rewrite_location_map(refused_root, update)
                refused = self.run_verifier(refused_root)
                self.assertEqual(refused.returncode, 2)
                self.assertIn("atomic receipt", refused.stderr)

            exact_claim_root = Path(temporary) / "refused-coherent-exact-map-claim"
            self.make_publication(exact_claim_root, "v2", atomic_receipt=True)
            manifest_path = exact_claim_root / "studio.project.json"
            manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
            index_row = next(row for row in manifest["artifacts"] if row["id"] == "csharp-hls-design-index")
            index_path = exact_claim_root / index_row["relativePath"]
            index = json.loads(index_path.read_text(encoding="utf-8"))
            index["roots"][0]["rtlMapping"] = "ExactLocationCandidate"
            index_bytes = json.dumps(index, separators=(",", ":")).encode()
            index_path.write_bytes(index_bytes)
            index_row.update(sha256=sha(index_bytes), byteLength=len(index_bytes))
            manifest_path.write_text(json.dumps(manifest, separators=(",", ":")), encoding="utf-8")
            self.rewrite_receipt(exact_claim_root, lambda receipt: receipt["designIndex"].update(
                sha256=sha(index_bytes)))
            def claim_exact(location_map):
                row = location_map["roots"][0]
                row.update(status="ExactLocationCandidate", reason=None,
                    symbolIdentitySha256="1" * 64, sourcePath="sample.cs", sourceSha256="2" * 64,
                    sourceSpanStart=0, sourceSpanLength=1, sourceSpanSha256="2" * 64,
                    sourceLine=1, sourceColumn=1, hwirArtifactId="design-add",
                    canonicalHwirSha256=sha((exact_claim_root / "snapshots/sample/design.hwir.json").read_bytes()),
                    hwirOutputNodeId="n0", rtlArtifactId="rtl-add",
                    rtlArtifactSha256=sha((exact_claim_root / "snapshots/sample/rtl.sv").read_bytes()),
                    rtlModule="hls_add", rtlSignal="result", rtlLine=1, rtlColumn=1)
            self.rewrite_location_map(exact_claim_root, claim_exact)
            self.rewrite_receipt(exact_claim_root, lambda receipt: receipt.update(
                rtlMapping="ExactLocationCandidate"))
            refused_exact_claim = self.run_verifier(exact_claim_root)
            self.assertEqual(refused_exact_claim.returncode, 2)
            self.assertIn("atomic receipt", refused_exact_claim.stderr)

            nonselected_exact_root = Path(temporary) / "refused-coherent-nonselected-exact-map-claim"
            self.make_publication(nonselected_exact_root, "v2", atomic_receipt=True)
            manifest_path = nonselected_exact_root / "studio.project.json"
            manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
            index_row = next(row for row in manifest["artifacts"] if row["id"] == "csharp-hls-design-index")
            index_path = nonselected_exact_root / index_row["relativePath"]
            index = json.loads(index_path.read_text(encoding="utf-8"))
            extra_index_root = dict(index["roots"][0], rootId="z-extra", rtlMapping="ExactLocationCandidate")
            index["roots"].append(extra_index_root)
            index_bytes = json.dumps(index, separators=(",", ":")).encode()
            index_path.write_bytes(index_bytes)
            index_row.update(sha256=sha(index_bytes), byteLength=len(index_bytes))
            manifest_path.write_text(json.dumps(manifest, separators=(",", ":")), encoding="utf-8")
            self.rewrite_receipt(nonselected_exact_root, lambda receipt: receipt["designIndex"].update(
                sha256=sha(index_bytes)))

            def claim_nonselected_exact(location_map):
                base = location_map["roots"][0]
                exact = dict(base, rootId="z-extra", status="ExactLocationCandidate", reason=None,
                    symbolIdentitySha256="1" * 64, sourcePath="sample.cs", sourceSha256="2" * 64,
                    sourceSpanStart=0, sourceSpanLength=1, sourceSpanSha256="2" * 64,
                    sourceLine=1, sourceColumn=1, hwirArtifactId="design-add",
                    canonicalHwirSha256=sha((nonselected_exact_root / "snapshots/sample/design.hwir.json").read_bytes()),
                    hwirOutputNodeId="n0", rtlArtifactId="rtl-add",
                    rtlArtifactSha256=sha((nonselected_exact_root / "snapshots/sample/rtl.sv").read_bytes()),
                    rtlModule="hls_add", rtlSignal="result", rtlLine=1, rtlColumn=1)
                location_map["roots"].append(exact)

            self.rewrite_location_map(nonselected_exact_root, claim_nonselected_exact)
            refused_nonselected_exact = self.run_verifier(nonselected_exact_root)
            self.assertEqual(refused_nonselected_exact.returncode, 2)
            self.assertIn("bounded wrap-add checker cannot independently verify a nonselected root location",
                          refused_nonselected_exact.stderr)


if __name__ == "__main__":
    unittest.main()
