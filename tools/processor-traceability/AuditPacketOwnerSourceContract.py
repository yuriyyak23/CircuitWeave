#!/usr/bin/env python3
"""Capture selected active packet-owner source identities against pinned Golden."""
from __future__ import annotations

import argparse
import hashlib
import json
import pathlib
import subprocess
from datetime import datetime, timezone

GOLDEN = "6946ccab9d888f7dae0a4d8e18480f436138acd9"
MODEL_HEAD = "1bfe41a49cf11c80fa6c6aee87accb54b78b331f"
RELATIVE = {
    "packetOwnerCaller": "HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/CPU_Core.PacketOwnerIssue.cs",
    "schedulerPacketOwner": "HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/Admission/MicroOpScheduler.PacketOwner.cs",
    "schedulerAdmission": "HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/Admission/MicroOpScheduler.Admission.cs",
    "issuePacketCreate": "HybridCPU_ISE/CloseToHSL/Core/Pipeline/Core/RuntimeClusterAdmissionPreparation.BundleIssuePacket.cs",
    "stageFlow": "HybridCPU_ISE/CloseToHSL/Core/Pipeline/ExecutionFlow/StageFlow/CPU_Core.PipelineExecution.StageFlow.cs",
}


def run(args: list[str], cwd: pathlib.Path) -> bytes:
    return subprocess.run(args, cwd=cwd, check=True, stdout=subprocess.PIPE).stdout


def digest(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def main() -> None:
    p = argparse.ArgumentParser()
    p.add_argument("--model-root", type=pathlib.Path, required=True)
    p.add_argument("--golden-repo", type=pathlib.Path, required=True)
    p.add_argument("--output", type=pathlib.Path, required=True)
    a = p.parse_args()
    model, golden = a.model_root.resolve(), a.golden_repo.resolve()
    head = run(["git", "rev-parse", "HEAD"], model).decode().strip()
    golden_head = run(["git", "rev-parse", "HEAD"], golden).decode().strip()
    if head != MODEL_HEAD or golden_head != GOLDEN:
        raise SystemExit(f"Refused: model HEAD={head}, Golden HEAD={golden_head}")
    golden_status = run(["git", "status", "--porcelain"], golden).decode().strip()
    if golden_status:
        raise SystemExit("Refused: pinned Golden checkout is dirty")

    inputs = {}
    for role, relative in RELATIVE.items():
        active_path = model / relative.replace("/", "\\")
        active_bytes = active_path.read_bytes()
        active_text = active_bytes.decode("utf-8-sig")
        blob = subprocess.run(
            ["git", "show", f"{GOLDEN}:{relative}"], cwd=golden,
            stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
        )
        golden_bytes = blob.stdout if blob.returncode == 0 else None
        needles = {
            "packetOwnerCaller": ["TryPreparePacketOwnerScalarIssue", "TryIssuePacketOwnerScalars", "issuedMask != selectedMask"],
            "schedulerPacketOwner": ["TryIssuePacketOwnerScalars", "TryClassAdmission", "TryMaterializeLane", "issuedWorkingMask"],
            "schedulerAdmission": ["TryMaterializeLane", "permittedLanes", "PinnedLaneConflict"],
            "issuePacketCreate": ["Create(", "occupiedPhysicalLaneMask", "TryAssignToPacket", "PostStageBIssuedAttempt"],
            "stageFlow": ["ExecutePipelineCycle", "PreparePacketOwnerWorkingEntries"],
        }[role]
        lines = active_text.splitlines()
        locations = {}
        for needle in needles:
            hits = [i + 1 for i, line in enumerate(lines) if needle in line]
            if not hits:
                raise SystemExit(f"Expected source anchor missing: {role}:{needle}")
            locations[needle] = hits[:24]
        inputs[role] = {
            "path": str(active_path),
            "relativePath": relative,
            "activeSha256": digest(active_bytes),
            "activeLength": len(active_bytes),
            "goldenBlobPresent": golden_bytes is not None,
            "goldenRawBlobSha256": digest(golden_bytes) if golden_bytes is not None else None,
            "goldenRawBlobLength": len(golden_bytes) if golden_bytes is not None else None,
            "sameRawBytes": golden_bytes == active_bytes if golden_bytes is not None else None,
            "sourceAnchors": locations,
        }

    caller = (model / RELATIVE["packetOwnerCaller"].replace("/", "\\")).read_text(encoding="utf-8-sig")
    scheduler = (model / RELATIVE["schedulerPacketOwner"].replace("/", "\\")).read_text(encoding="utf-8-sig")
    if "if (!admitted)" not in caller or "issuedMask != selectedMask" not in caller:
        raise SystemExit("Packet-owner ordered-prefix retry behavior anchors changed")
    if "OrderBy(e => (e.WorkingSlotId.Value - currentSlot + BundleMetadata.BundleSlotCount) % BundleMetadata.BundleSlotCount)" not in scheduler:
        raise SystemExit("Scheduler cyclic owner order anchor changed")
    payload = {
        "schema": "circuitweave.packet-owner-source-contract-audit/v1",
        "status": "PASS_SOURCE_IDENTITY_AND_CALL_PATH_ONLY",
        "capturedAtUtc": datetime.now(timezone.utc).isoformat(),
        "modelHead": head,
        "modelTree": "dirty; every active result below identifies selected working bytes by SHA256",
        "goldenCommit": GOLDEN,
        "goldenCheckout": str(golden),
        "goldenCheckoutClean": True,
        "inputs": inputs,
        "contractFindings": [
            "Active CPU_Core packet-owner handoff calls MicroOpScheduler.TryIssuePacketOwnerScalars for selected original working entries.",
            "Caller treats a failed grant as no issue; a partial issuedWorkingMask rebuilds the packet for the denied suffix and clears its unissued identity templates.",
            "Scheduler reconstructs occupancy from executable packet lanes, cycles selected entries from currentSlot, runs class admission before TryMaterializeLane, restricts Stage B permittedLanes to the requested physical packet lane, and accumulates issue mask and occupancy only after successful materialization.",
            "The CPU_Core.PacketOwnerIssue.cs and MicroOpScheduler.PacketOwner.cs source paths are absent from the pinned Golden commit; no active-vs-Golden behavior equivalence is claimed for this integration seam.",
        ],
        "limits": [
            "Source audit only; no runtime trace or executable HWIR/RTL for this call chain.",
            "No physical clock/reset/stall/handshake contract or CPU retire equivalence.",
            "No claim that source-selected private lane state equals RTL scheduler state.",
        ],
    }
    out = a.output.resolve()
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text(json.dumps(payload, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"status": payload["status"], "output": str(out), "inputs": {k: v["activeSha256"] for k, v in inputs.items()}}))


if __name__ == "__main__":
    main()
