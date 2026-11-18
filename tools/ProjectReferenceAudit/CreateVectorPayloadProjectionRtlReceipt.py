#!/usr/bin/env python3
"""Close the pinned provenance chain for the active dirty vector payload HWIR/RTL slice."""
from __future__ import annotations

import hashlib
import json
import pathlib

ROOT = pathlib.Path(__file__).resolve().parents[2]
MODEL = pathlib.Path(r"C:\Users\Yuriy\Desktop\HybridCPU ISE")
BASE = ROOT / "artifacts/processor-20261114/vector-payload-projection-active-v2"
GOLDEN = "6946ccab9d888f7dae0a4d8e18480f436138acd9"


def sha(path: pathlib.Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main() -> int:
    probe = json.loads((BASE / "active-release-projection-probe-v2.json").read_text(encoding="utf-8"))
    hwir = json.loads((BASE / "payload-projection-hwir-receipt-v2.json").read_text(encoding="utf-8"))
    source_map = json.loads((BASE / "payload-projection-hwir-source-map.json").read_text(encoding="utf-8"))
    check = json.loads((BASE / "rtl-independent-check.json").read_text(encoding="utf-8"))
    original = json.loads((ROOT / "artifacts/processor-20261114/vector-payload-projection-active-v1/receipt.json").read_text(encoding="utf-8"))
    prefix = str(MODEL) + "\\"
    captured = {item["path"].replace(prefix, "").replace("\\", "/").casefold(): item["sha256"] for item in original["sourceInputs"]}
    source_inputs = [{"path": "HybridCPU_ISE/CloseToHSL/Core/Decoder/DeclarativeDecoderStages.cs", "sha256": "011180c77eb0f82795a8e36abacd560d35bcf91a2a771b630fd93f7a51c226f2"}]
    source_inputs.extend(source_map["dependencySources"])
    source_inputs.append({"path": "HybridCPU_ISE/NonRTL/Arch/OpcodeInfo.Registry.Helpers.cs", "sha256": "b66a11990d893dfa7685e8c7ab187b9ee476096826f2e8161f1f8356e6d6d642"})
    if len(source_inputs) != 12:
        raise SystemExit(f"expected 12 Csc source inputs, got {len(source_inputs)}")
    for source in source_inputs:
        if captured.get(source["path"].casefold()) != source["sha256"]:
            raise SystemExit(f"source hash is not in the captured Release Csc source closure: {source['path']}")
        actual = sha(MODEL / source["path"])
        if actual != source["sha256"]:
            raise SystemExit(f"working source bytes changed for {source['path']}: {actual}")
    if probe["modelAssemblySha256"] != "2d535c66bcdaebd882b34782c4f94b2eba2016c089bf3f191a6d745637d38e9e":
        raise SystemExit("captured Release assembly identity changed")
    if check["status"] != "PASS" or not hwir["validatorAccepted"] or not hwir["canonicalRoundTrip"]:
        raise SystemExit("HWIR or independent RTL simulation receipt is not passing")

    output_names = [
        "active-release-projection-probe-v2.json", "payload-projection-hwir-receipt-v2.json",
        "payload-projection-hwir.canonical.json", "payload-projection-hwir-source-map.json",
        "payload-projection.mlir", "payload-projection.sv", "circt-version.txt",
        "circt-export.stderr.txt", "payload-projection-icarus-tb.sv", "rtl-independent-check.json",
    ]
    artifacts = {name: sha(BASE / name) for name in output_names}
    receipt = {
        "schema": "circuitweave.processor.vector-payload-projection-rtl-provenance.v1",
        "status": "PASS_BOUNDED_ACTIVE_DIRTY_HWIR_TO_RTL_AND_INDEPENDENT_ICARUS_CHECK",
        "source": {
            "producerHead": "b998958797938feb219ae3cc641b9c087becc78f",
            "modelHead": "1bfe41a49cf11c80fa6c6aee87accb54b78b331f",
            "modelWorkingTreeDirty": True,
            "goldenCommit": GOLDEN,
            "goldenSelectorSourcesPresent": False,
            "capturedReleaseAssemblySha256": probe["modelAssemblySha256"],
            "releaseConfiguration": probe["modelConfiguration"],
            "cscClosure": "artifacts/processor-20261114/csc-raw-task-parameters-release-v2/closure.json",
            "cscClosureSha256": "8f7d1b7691a82f50b6489a2947cdb8e73c3990ab63f2c13330e435cdc80acc86",
            "semanticInventory": "artifacts/processor-20261114/csc-raw-task-parameters-release-v2/replay-inputs-options-v1/release-semantic-inventory-options-v1.json",
            "semanticInventorySha256": "1d76f080708b3937ea870b14f2121aa3087c134c3e0ec4e26dce23f90dbc1ea5",
            "releaseCscSourceInputsRehashed": len(source_inputs),
            "sourceInputs": source_inputs,
        },
        "hwir": {
            "artifact": "artifacts/processor-20261114/vector-payload-projection-active-v2/payload-projection-hwir.canonical.json",
            "sha256": artifacts["payload-projection-hwir.canonical.json"],
            "digest": hwir["canonicalDigest"],
            "receiptSha256": artifacts["payload-projection-hwir-receipt-v2.json"],
            "validatorDiagnostics": hwir["validatorDiagnostics"],
            "profile": "hwp-hwir-comb-v1",
            "moduleId": hwir["moduleId"],
            "portCount": hwir["portCount"],
            "nodeCount": hwir["nodeCount"],
            "instructionPayloadFields": hwir["instructionFieldCount"],
            "numericPolicyFields": hwir["numericPolicyFieldCount"],
            "layoutPolicyFields": hwir["layoutPolicyFieldCount"],
            "latencyCycles": 0,
            "initiationInterval": 1,
        },
        "rtl": {
            "artifact": "artifacts/processor-20261114/vector-payload-projection-active-v2/payload-projection.sv",
            "sha256": artifacts["payload-projection.sv"],
            "mlir": "artifacts/processor-20261114/vector-payload-projection-active-v2/payload-projection.mlir",
            "mlirSha256": artifacts["payload-projection.mlir"],
            "sourceMap": "artifacts/processor-20261114/vector-payload-projection-active-v2/payload-projection-hwir-source-map.json",
            "sourceMapSha256": artifacts["payload-projection-hwir-source-map.json"],
            "publicationScope": "bounded candidate; source traceable; not architectural RTL",
        },
        "circt": {
            "tool": "circt-opt --export-verilog",
            "release": "firtool-1.160.0",
            "versionArtifact": "artifacts/processor-20261114/vector-payload-projection-active-v2/circt-version.txt",
            "executableSha256": "187c0c0f0f1464a58997a3e99ca96560cc002b97276cc38c12c28addf0112c4e",
            "stderrSha256": artifacts["circt-export.stderr.txt"],
        },
        "independentSimulation": {
            "report": "artifacts/processor-20261114/vector-payload-projection-active-v2/rtl-independent-check.json",
            "reportSha256": artifacts["rtl-independent-check.json"],
            "simulator": "Icarus Verilog 12.0",
            "iverilogSha256": "a6681e0b577dcfc4ea83d1591a5714710b0b3535ebb36491ee8177553bab9631",
            "vvpSha256": "e0a087a4906d5a9cd1b0b85c9b4c2081704c2c9bcd94f224437fc56b15fc440d",
            "testbench": "artifacts/processor-20261114/vector-payload-projection-active-v2/payload-projection-icarus-tb.sv",
            "testbenchSha256": artifacts["payload-projection-icarus-tb.sv"],
            "opcodeValues": 65536,
            "metadataVariantsPerOpcode": 2,
            "exactCapturedCSharpProjectionSampleChecks": hwir["exactCSharpProjectionSampleChecks"],
            "checks": "selector; payload pass-through when selected; nullable policy valid = selected AND metadata-present; valid policy field pass-through; exact reflected C# payload/policy record sample",
        },
        "artifacts": artifacts,
        "reproduction": {
            "buildAndLower": "dotnet run --project tools/ProjectReferenceAudit/VectorPayloadSelectorHwir/VectorPayloadSelectorHwir.csproj -- artifacts/processor-20261114/vector-payload-projection-active-v2/active-release-projection-probe-v2.json artifacts/processor-20261114/vector-payload-projection-active-v2/payload-projection-hwir-receipt-v2.json",
            "emit": "wsl.exe bash -lc \"circt-opt --export-verilog <payload-projection.mlir> -o /dev/null > <payload-projection.sv>\"",
            "simulate": "wsl.exe bash -lc \"python3 tools/ProjectReferenceAudit/VerifyVectorPayloadProjectionRtl.py --hwir <payload-projection-hwir.canonical.json> --rtl <payload-projection.sv> --probe <active-release-projection-probe-v2.json> --testbench <payload-projection-icarus-tb.sv> --executable <payload-projection-icarus.vvp> --report <rtl-independent-check.json>\"",
        },
        "limitations": [
            "Active dirty source only; no pinned-Golden parity because decoder/helper files are absent there.",
            "No policy semantic validation, MatrixTile execution, CPU integration, architectural proof, clock, reset, stall or trap behavior.",
            "Icarus verifies this bounded RTL projection against selector/pass-through behavior and exact reflected C# payload/policy record values only.",
            "No waveform or Studio project bundle/UI load was produced in this slice.",
        ],
    }
    path = BASE / "payload-projection-rtl-receipt-v1.json"
    path.write_text(json.dumps(receipt, indent=2) + "\n", encoding="utf-8")
    print(f"PASS payload-projection RTL provenance {sha(path)}; rehashed {len(source_inputs)} active model inputs")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
