#!/usr/bin/env python3
"""Independently validate the bounded active-model singleton Store runtime receipt."""
from __future__ import annotations

import argparse
import hashlib
import json
import sys
from pathlib import Path


EXPECTED = {
    "CPU_Core.PacketOwnerIssue.cs": "801d1197e9e80b530143d770c9c9cf78ea1a83432f989f0b0d2eab92af402203",
    "MicroOpScheduler.PacketOwner.cs": "1c9194930d14c1f1521c4eab6dd63b10438f45513088960e57ab1800929bd95f",
}


def sha(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def require(condition: bool, message: str) -> None:
    if not condition:
        raise ValueError(message)


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("receipt", type=Path)
    parser.add_argument("--source-root", type=Path, required=True)
    parser.add_argument("--capture-receipt", type=Path, required=True)
    parser.add_argument("--runtime-run-summary", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    receipt_path = args.receipt.resolve(strict=True)
    source_root = args.source_root.resolve(strict=True)
    capture_path = args.capture_receipt.resolve(strict=True)
    runtime_summary_path = args.runtime_run_summary.resolve(strict=True)
    output = args.output.resolve()
    data = json.loads(receipt_path.read_text(encoding="utf-8-sig"))
    capture = json.loads(capture_path.read_text(encoding="utf-8-sig"))
    runtime_summary = json.loads(runtime_summary_path.read_text(encoding="utf-8-sig").splitlines()[-1])
    sources = {
        "CPU_Core.PacketOwnerIssue.cs": source_root / "CloseToHSL/Core/Pipeline/Scheduling/CPU_Core.PacketOwnerIssue.cs",
        "MicroOpScheduler.PacketOwner.cs": source_root / "CloseToHSL/Core/Pipeline/Scheduling/Admission/MicroOpScheduler.PacketOwner.cs",
    }
    source_hashes = {name: sha(path) for name, path in sources.items()}
    require(source_hashes == EXPECTED, "Active packet-owner source bytes differ from the audited input hashes.")
    require(data.get("schema") == "circuitweave.packet-owner-store-runtime-probe/v1", "Unexpected Store probe schema.")
    require(data.get("status") == "PASS_ACTIVE_MODEL_CANONICAL_SINGLETON_STORE", "Runtime Store probe did not pass.")
    require(data.get("activeSources") == {"callerSha256": EXPECTED["CPU_Core.PacketOwnerIssue.cs"],
            "schedulerSha256": EXPECTED["MicroOpScheduler.PacketOwner.cs"]}, "Store probe receipt does not bind active caller/scheduler bytes.")
    model = Path(data["modelAssembly"])
    require(model.is_file() and sha(model) == data["modelAssemblySha256"], "Model assembly is missing or has a different SHA-256.")
    require(data["modelAssemblySha256"] == runtime_summary["modelAssemblySha256"], "Store probe model assembly differs from the v241 captured telemetry build.")
    require(capture.get("status") == "TEST_TELEMETRY_ONLY_SHADOW_SOURCE" and
            capture.get("sourceSha256") == EXPECTED["CPU_Core.PacketOwnerIssue.cs"], "Store probe capture receipt does not bind the active caller source.")
    telemetry_summary = runtime_summary.get("callerLocalSelectedMaskCapture", {})
    require(capture.get("instrumentedSourceSha256") == telemetry_summary.get("instrumentedCallerSourceSha256") and
            capture.get("instrumentedTelemetryStateSha256") == telemetry_summary.get("instrumentedTelemetryStateSha256"),
            "Store probe model does not match the test-only instrumented sources in the build summary.")
    instruction = data["instruction"]
    require(instruction == {"mnemonic": "SW", "immediate": 4, "baseRegister": 1, "sourceRegister": 2,
            "target": 0x8004, "sentinel": 0xA5A5A5A5, "storeValue": 0x12345678},
            "Encoded Store scenario operands differ from the agreed canonical singleton probe.")
    observations = data["cpuCycleObservations"]
    require(2 <= len(observations) <= 32, "Unexpected number of software cycle observations.")
    admission_rows = [row for row in observations if row.get("storeLanes")]
    require(len(admission_rows) == 1, "Expected exactly one observed Store carrier packet.")
    admitted = admission_rows[0]
    telemetry = admitted["telemetry"]
    packet = admitted["packet"]
    require(telemetry["LocalSelectedValid"] and telemetry["CaptureCycle"] == admitted["runtimeCycleCount"],
            "Caller-local selected mask was not captured fresh for the Store packet.")
    require(telemetry["admitted"] and telemetry["reason"] == "None" and
            telemetry["LocalSelected"] == telemetry["selected"] == telemetry["issued"] == 1,
            "Singleton Store source-slot selection/admission/issue masks differ.")
    require(telemetry["PhysicalExecutable"] in (0x10, 0x20) and
            telemetry["NonScalarExecutable"] == telemetry["PhysicalExecutable"],
            "Singleton Store must occupy exactly physical lane 4 or lane 5.")
    require(packet["UsesIssuePacketAsExecutionSource"] and packet["SelectedSlotMask"] == 1 and packet["ScalarIssueMask"] == 0,
            "Store source slot was not handed off in the auxiliary selection mask.")
    lanes = admitted["storeLanes"]
    require(len(lanes) == 1, "Expected exactly one Store carrier in the packet.")
    lane = lanes[0]
    require(lane["occupied"] and lane["runtimeType"].endswith("StoreMicroOp") and lane["attemptCurrent"],
            "Store packet lane does not carry a current active Store attempt.")
    require(lane["physicalLane"] in (4, 5) and lane["physicalLane"] == lane["scheduledPhysicalLane"] and
            lane["sourceSlot"] == lane["workingSlotIndex"] == 0 and lane["scheduledVirtualThread"] == 0,
            "Store source-slot/attempt/physical-lane identity mapping failed.")
    require(lane["canonicalStorePlan"] == {"SourceRegisterId": 2, "BaseRegisterId": 1,
            "SignedDisplacement": 4, "AccessSize": 4, "bindingOpcode": 174},
            "Decoded canonical Store plan differs from the source operands.")
    require(all(not row["targetChanged"] for row in observations[:-1]), "Store target changed before the final commit observation.")
    require(observations[-1]["targetCommitted"] and observations[-1]["targetChanged"], "Final cycle does not observe the committed Store value.")
    require(data["resultMemoryBytes"] == "78563412", "Committed little-endian SW bytes differ from the source register.")
    independent = {
        "schema": "circuitweave.packet-owner-store-independent-check/v1",
        "status": "INDEPENDENT_ACTIVE_MODEL_SINGLETON_STORE_RECEIPT_PASS",
        "inputReceiptSha256": sha(receipt_path),
        "modelAssemblySha256": data["modelAssemblySha256"],
        "telemetryCaptureReceiptSha256": sha(capture_path),
        "runtimeBuildSummarySha256": sha(runtime_summary_path),
        "activeSourceHashes": source_hashes,
        "observations": {"softwareCycles": len(observations), "admissionRows": len(admission_rows),
            "sourceSlotMask": telemetry["LocalSelected"], "issuedSourceMask": telemetry["issued"],
            "physicalExecutableMask": telemetry["PhysicalExecutable"], "physicalLane": lane["physicalLane"],
            "canonicalPlan": lane["canonicalStorePlan"], "noMemoryChangeBeforeCommit": True,
            "committedBytesLittleEndian": data["resultMemoryBytes"]},
        "trust": "SoftwareRuntimeOnly",
        "limitations": ["One canonical singleton SW scenario.", "Software pipeline cycle observation; no physical clock/reset/stall or RAM-port cycle model.",
            "No Store HWIR/RTL, paired-store proof, replay/trap, CPU-top or pinned-Golden parity."],
    }
    output.parent.mkdir(parents=True, exist_ok=True)
    output.write_text(json.dumps(independent, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"status": independent["status"], "cycles": len(observations), "output": str(output)}))


if __name__ == "__main__":
    try:
        main()
    except (KeyError, ValueError, OSError, json.JSONDecodeError) as exc:
        print(f"FAIL: {exc}", file=sys.stderr)
        raise SystemExit(1)
