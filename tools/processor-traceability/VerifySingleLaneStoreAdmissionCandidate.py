#!/usr/bin/env python3
"""Independently check the bounded scalar-store admission HWIR/RTL evidence."""
from __future__ import annotations

import argparse
import hashlib
import itertools
import json
from pathlib import Path
import subprocess
import xml.etree.ElementTree as ET


ACTIVE_HEAD = "1bfe41a49cf11c80fa6c6aee87accb54b78b331f"
GOLDEN = "6946ccab9d888f7dae0a4d8e18480f436138acd9"
SOURCE_SHA = "6d7a0d7b72f2594701dd49bedb6a5a6d0eb500ea19091d1024c1d98cb556d551"


def sha(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def read_json(path: Path):
    return json.loads(path.read_text(encoding="utf-8"))


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--candidate", type=Path, required=True)
    parser.add_argument("--runtime-receipt", type=Path, required=True)
    parser.add_argument("--current-source", type=Path, required=True)
    parser.add_argument("--golden-git-dir", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    candidate = args.candidate.resolve(strict=True)
    output = args.output.resolve()
    if output.exists():
        raise SystemExit(f"output must be new: {output}")

    names = [
        "single-lane-store-admission.hwir.json",
        "single-lane-store-admission.mlir",
        "single-lane-store-admission.sv",
        "single-lane-store-admission.vectors.json",
        "single-lane-store-admission.tb.sv",
        "source-MemoryCycleController.cs",
        "candidate-provenance.json",
        "simulation.log",
    ]
    hashes = {name: sha((candidate / name).read_bytes()) for name in names}
    captured_source = (candidate / "source-MemoryCycleController.cs").read_bytes()
    current_source = args.current_source.read_bytes()
    if sha(captured_source) != SOURCE_SHA or captured_source != current_source:
        raise SystemExit("captured source does not match pinned active bytes/current source")

    provenance = read_json(candidate / "candidate-provenance.json")
    if provenance["status"] != "SOURCE_BOUND_COMBINATIONAL_ADMISSION_CANDIDATE" or \
            provenance["modelHead"] != ACTIVE_HEAD or provenance["goldenCommit"] != GOLDEN or \
            provenance["source"]["sha256"] != SOURCE_SHA:
        raise SystemExit("candidate provenance identity mismatch")

    vectors = read_json(candidate / "single-lane-store-admission.vectors.json")
    domains = itertools.product([0, 1, 2, 3, 4, 7, 8, 9], [0, 1, 2, 3, 4, 8, 9], [0, 7, 8, 9])
    expected_rows = []
    for size, data_length, outstanding in domains:
        valid = size in (1, 2, 4, 8) and data_length >= size
        expected_rows.append({
            "size": size,
            "dataLength": data_length,
            "outstanding": outstanding,
            "expectedAccepted": valid and outstanding < 8,
            "expectedBackpressured": valid and outstanding >= 8,
            "expectedRejected": not valid,
        })
    if vectors != expected_rows or len(vectors) != 224:
        raise SystemExit("finite truth table differs from independent admission contract")
    if any(sum(bool(row[key]) for key in ("expectedAccepted", "expectedBackpressured", "expectedRejected")) != 1
           for row in vectors):
        raise SystemExit("status outputs are not one-hot in the independent truth table")

    testbench = (candidate / "single-lane-store-admission.tb.sv").read_text(encoding="ascii")
    if testbench.count("check(64'd") != 224:
        raise SystemExit("RTL testbench does not contain one directed call per oracle vector")
    simulation = (candidate / "simulation.log").read_text(encoding="utf-8").splitlines()
    if not simulation or simulation[0].strip() != "PASS single-lane store admission vectors=224":
        raise SystemExit("Icarus simulation receipt is not the expected passing run")

    runtime = read_json(args.runtime_receipt)
    if runtime["activeModelHead"] != ACTIVE_HEAD or runtime["goldenCommit"] != GOLDEN or \
            runtime["rawBlobCount"] != 3091 or not runtime["tracesEqual"]:
        raise SystemExit("active/pinned-Golden runtime receipt identity or load trace mismatch")
    store = runtime["storeAdmission"]
    runtime_dir = args.runtime_receipt.resolve().parent
    active_trace_bytes = (runtime_dir / "active-store-admission-trace.jsonl").read_bytes()
    golden_trace_bytes = (runtime_dir / "golden-store-admission-trace.jsonl").read_bytes()
    if active_trace_bytes != golden_trace_bytes or sha(active_trace_bytes) != store["activeTraceSha256"] or \
            sha(golden_trace_bytes) != store["goldenTraceSha256"]:
        raise SystemExit("active and pinned-Golden raw store trace bytes do not match receipt")
    golden_manifest = read_json(runtime_dir / "golden-raw-blob-materialization.json")
    if golden_manifest["commit"] != GOLDEN or golden_manifest["fileCount"] != 3091:
        raise SystemExit("raw Golden manifest is not the pinned commit/file set")
    golden_controller = next(f for f in golden_manifest["files"] if f["path"] ==
                             "HybridCPU_ISE/CloseToHSL/Memory/Timing/MemoryCycleController.cs")
    raw_golden = subprocess.run(
        ["git", f"--git-dir={args.golden_git_dir.resolve()}", "cat-file", "blob", golden_controller["blob"]],
        check=True, capture_output=True).stdout
    if sha(raw_golden) != golden_controller["sha256"]:
        raise SystemExit("pinned Golden controller raw blob does not match its manifest SHA")
    for side in ("active", "golden"):
        trx = ET.parse(runtime_dir / f"{side}.trx").getroot()
        counters = next(node for node in trx.iter() if node.tag.endswith("ResultSummary")).find("{*}Counters")
        if counters is None or (counters.get("total"), counters.get("passed"), counters.get("failed")) != ("2", "2", "0"):
            raise SystemExit(f"{side} source-runtime test receipt does not show 2/2 pass")
    expected_store = [
        ("invalid-size-rejected", 0, "Rejected", 0, False),
        ("short-data-rejected", 0, "Rejected", 0, False),
        ("capacity-full", 8, "Accepted", 8, True),
        ("backpressured", 8, "Backpressured", 0, False),
        ("cancel-released-capacity", 8, "Accepted", 9, True),
    ]
    observed = store["observations"]
    actual_store = [(r["scenario"], r["outstandingSingleLaneScalarStores"], r["admissionStatus"],
                     r["admissionRequestId"], r["admissionRequestIdValid"]) for r in observed]
    if actual_store != expected_store or not store["tracesEqual"]:
        raise SystemExit("active/Golden scalar-store admission observations mismatch")
    if any(r["observedBytes"] != "a5a5a5a5a5a5a5a5" for r in observed):
        raise SystemExit("admission probe changed memory before a store effect was requested")

    receipt = {
        "schema": "circuitweave.single-lane-store-admission-independent-check/v1",
        "status": "PASS_SOURCE_BOUND_HWIR_RTL_AND_ACTIVE_GOLDEN_ADMISSION_TRACE",
        "activeModelHead": ACTIVE_HEAD,
        "goldenCommit": GOLDEN,
        "capturedSourceSha256": SOURCE_SHA,
        "sourceByteMatchCurrent": True,
        "vectorCount": len(vectors),
        "independentTruthTable": "PASS all 224 cases; size in {1,2,4,8}; dataLength >= size; capacity=8; one-hot status and request_id_valid=accepted",
        "iverilog": "PASS 224 vectors",
        "activeGoldenRuntime": {
            "receiptSha256": sha(args.runtime_receipt.read_bytes()),
            "rawStoreTraceSha256": sha(active_trace_bytes),
            "pinnedGoldenControllerRawSha256": sha(raw_golden),
            "storeAdmissionTraceEqual": store["tracesEqual"],
            "observations": len(observed),
            "memoryUnchangedBeforeEffect": True,
        },
        "artifactsSha256": hashes,
        "limitations": ["combinational admission only", "no persistent queue state", "no clock/reset or physical RAM contract", "no store service/effect or retirement equivalence"],
    }
    output.parent.mkdir(parents=True, exist_ok=True)
    output.write_text(json.dumps(receipt, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(receipt, indent=2))


if __name__ == "__main__":
    main()
