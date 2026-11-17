#!/usr/bin/env python3
"""Independently check the active-model paired Store gate diagnostic."""
import argparse
import hashlib
import json
from pathlib import Path


def sha(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--observations", type=Path, required=True)
    ap.add_argument("--model-root", type=Path, required=True)
    ap.add_argument("--model-assembly", type=Path, required=True)
    ap.add_argument("--out", type=Path, required=True)
    args = ap.parse_args()
    rows = json.loads(args.observations.read_text(encoding="utf-8"))
    row = next(r for r in rows if r["packet"]["PC"] == 0x1000 and r["storeLanes"])
    assert row["packet"]["SelectedSlotMask"] == 0x03
    assert row["banks"] == [0, 1]
    assert row["geometry"]["BankCount"] == 8 and row["geometry"]["BankWidthBytes"] == 64
    assert row["dependencies"]["memoryConflictMask"] == "0x0000000000000002"
    assert row["dependencies"]["pairHazard"] == "HardReject:MemoryBank"
    assert [lane["memoryAddress"] for lane in row["storeLanes"]] == [0x4000, 0x4040]
    assert [lane["memoryBankId"] for lane in row["storeLanes"]] == [0, 1]
    assert row["telemetry"]["PhysicalExecutable"] == 0x10
    assert row["telemetry"]["DraftAuxiliaryMask"] == 0x03
    assert len(row["storeLanes"]) == 2
    canonical_path = args.model_root / "CloseToHSL/Core/Legality/BundleLegalityAnalyzer.cs"
    canonical_text = "".join(canonical_path.read_text(encoding="utf-8").split())
    assert "memoryBankIntent:isMemoryOp?-1:-1," in canonical_text
    paths = {
        "caller": args.model_root / "CloseToHSL/Core/Pipeline/Scheduling/CPU_Core.PacketOwnerIssue.cs",
        "scheduler": args.model_root / "CloseToHSL/Core/Pipeline/Scheduling/Admission/MicroOpScheduler.PacketOwner.cs",
        "stageFlow": args.model_root / "CloseToHSL/Core/Pipeline/ExecutionFlow/StageFlow/CPU_Core.PipelineExecution.StageFlow.cs",
        "legality": args.model_root / "CloseToHSL/Core/Legality/BundleLegalityAnalyzer.cs",
        "dependencySummary": args.model_root / "CloseToHSL/Core/Decoder/DecodedBundleDescriptor.cs",
        "storeCarrier": args.model_root / "CloseToHSL/Core/Pipeline/MicroOps/Memory/MicroOp.LoadStore.cs",
        "canonicalStoreFacts": args.model_root / "CloseToHSL/Core/Decoder/CanonicalDecodedContracts.cs",
    }
    source_hashes = {name: sha(path) for name, path in paths.items()}
    assert source_hashes["caller"] == "801d1197e9e80b530143d770c9c9cf78ea1a83432f989f0b0d2eab92af402203"
    assert source_hashes["scheduler"] == "1c9194930d14c1f1521c4eab6dd63b10438f45513088960e57ab1800929bd95f"
    assert source_hashes["legality"] == "24b1170ccf39102cd7eaa288c33fbbeb55669fd5d09bf2c681b0020467125514"
    assert source_hashes["canonicalStoreFacts"] == "6ffd418a7591586832d1c4393d0613010267aebd9a6350034fad85e6c41b0ef6"
    result = {
        "schema": "circuitweave.packet-owner-paired-store-hazard-check/v2",
        "status": "INDEPENDENT_ACTIVE_MODEL_PAIRED_STORE_BANK_INTENT_GATE_BLOCKER_CONFIRMED",
        "observationSha256": sha(args.observations),
        "runtimeAssemblySha256": sha(args.model_assembly),
        "runtimeAssemblySource": "v241 TESTING-only telemetry shadow build; original owner logic retained",
        "observed": {
            "sourceSlotsInCandidate": "0x03",
            "physicalBanks": [0, 1],
            "bankGeometry": "8x64",
            "memoryConflictMask": "0x0000000000000002",
            "pairHazard": "HardReject:MemoryBank",
            "lateCarrierAddresses": ["0x4000", "0x4040"],
            "lateCarrierBankIds": [0, 1],
            "canonicalOrdinaryMemoryIntent": -1,
            "physicalExecutableMask": "0x10",
            "pairedAdmissionMaskRequiredByCaller": "0x30",
        },
        "sourceHashes": source_hashes,
        "scope": "Confirms that the active canonical decode dependency summary hard-rejects the pair even though the later execution carriers resolve to distinct bank IDs; does not prove a general model defect, physical RAM behavior, RTL, or Golden parity.",
    }
    args.out.parent.mkdir(parents=True, exist_ok=True)
    args.out.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"status": result["status"], "out": str(args.out)}))


if __name__ == "__main__":
    main()
