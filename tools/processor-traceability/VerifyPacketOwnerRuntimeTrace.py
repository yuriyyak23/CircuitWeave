#!/usr/bin/env python3
"""Independently validate captured active-model packet-owner runtime cases."""

from __future__ import annotations

import argparse
import hashlib
import itertools
import json
from collections import Counter
from pathlib import Path

GOLDEN = "6946ccab9d888f7dae0a4d8e18480f436138acd9"
MODEL_HEAD = "1bfe41a49cf11c80fa6c6aee87accb54b78b331f"
EXPECTED_SOURCES = {
    "CPU_Core.PacketOwnerIssue.cs": "801d1197e9e80b530143d770c9c9cf78ea1a83432f989f0b0d2eab92af402203",
    "MicroOpScheduler.PacketOwner.cs": "1c9194930d14c1f1521c4eab6dd63b10438f45513088960e57ab1800929bd95f",
    "MicroOpScheduler.Admission.cs": "6cdd37f43a0a58c0b887f9e8bffe9d2d17abb5d404f7ace70fead05db4edbe25",
    "CPU_Core.PipelineExecution.StageFlow.cs": "672e9d2523dd04068dc63650a7f52a7df67a904abe57c5639abb3b8b89d2317e",
}
OPCODE_RESULTS = {39: 42, 40: (1 << 64) - 4, 49: 4, 50: 23, 51: 19}


def sha256(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(block)
    return h.hexdigest()


def require(condition: bool, message: str) -> None:
    if not condition:
        raise ValueError(message)


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--observations", required=True, type=Path)
    parser.add_argument("--source-root", required=True, type=Path)
    parser.add_argument("--model-assembly", required=True, type=Path)
    parser.add_argument("--runner-assembly", required=True, type=Path)
    parser.add_argument("--receipt", required=True, type=Path)
    args = parser.parse_args()

    active_scheduling = args.source_root / "CloseToHSL" / "Core" / "Pipeline" / "Scheduling"
    active_paths = {
        "CPU_Core.PacketOwnerIssue.cs": active_scheduling / "CPU_Core.PacketOwnerIssue.cs",
        "MicroOpScheduler.PacketOwner.cs": active_scheduling / "Admission" / "MicroOpScheduler.PacketOwner.cs",
        "MicroOpScheduler.Admission.cs": active_scheduling / "Admission" / "MicroOpScheduler.Admission.cs",
        "CPU_Core.PipelineExecution.StageFlow.cs": args.source_root / "CloseToHSL" / "Core" / "Pipeline" / "ExecutionFlow" / "StageFlow" / "CPU_Core.PipelineExecution.StageFlow.cs",
    }
    active_hashes = {name: sha256(path) for name, path in active_paths.items()}
    require(active_hashes == EXPECTED_SOURCES, "Current active source bytes differ from the audited packet-owner input bytes.")
    model_assembly_hash = sha256(args.model_assembly)
    require(model_assembly_hash == "e609dcde0adb3c7c97913a2f9b3bab15deaf8d80d3efa490adf03fcb9ef25cdd", "Model assembly identity differs from direct isolated build.")

    rows = []
    with args.observations.open("r", encoding="utf-8") as source:
        for line_number, line in enumerate(source, 1):
            require(bool(line.strip()), f"Empty observation at line {line_number}.")
            rows.append(json.loads(line))
    modes = ["Off", "Observe", "ColdWarm"]
    opcodes = sorted(OPCODE_RESULTS)
    expected_keys = set(itertools.product(modes, range(4), (2, 4), (False, True), (False, True), (False, True), opcodes))
    observed_keys = set()
    decision_counts: Counter[tuple[int, int, str]] = Counter()
    phase_counts: Counter[str] = Counter()
    cycle_observations = 0

    for row in rows:
        require(row.get("schema") == "circuitweave.packet-owner-runtime-case/v1", "Unexpected observation schema.")
        case = row["scenario"]
        key = (case["shadowFrontendMode"], case["vt"], case["width"], case["primed"], case["mutate"], case["coarseConflict"], case["opcode"])
        require(key not in observed_keys, f"Duplicate scenario: {key}")
        observed_keys.add(key)
        require(row["packet"]["pc"] == 0x1000, f"Unexpected issue packet PC: {key}")
        require(row["packet"]["unmappedSelectedSlotMask"] == 0, f"Unexpected unmapped selected slot: {key}")
        expected_grants = 1 if case["coarseConflict"] else case["width"]
        require(row["packet"]["scalarIssueMask"] == (1 << expected_grants) - 1, f"Wrong initial scalar issue prefix: {key}")
        require(len(row["attemptsAtGrant"]) == expected_grants, f"Wrong attempt count: {key}")
        require([attempt["packetLane"] for attempt in row["attemptsAtGrant"]] == list(range(expected_grants)), f"Packet attempt order mismatch: {key}")
        require(all(attempt["isCurrentAtGrant"] and attempt["scheduledPhysicalLane"] == attempt["packetLane"] and attempt["virtualThreadId"] == case["vt"] for attempt in row["attemptsAtGrant"]), f"Attempt identity mismatch: {key}")
        require(row["assertions"] == {
            "issuePacketIsExecutionSource": True,
            "uniqueLaneAttemptIdentity": True,
            "noEarlyRetire": True,
            "originalOrderedRetire": True,
            "staleAttemptRejected": case["mutate"],
        }, f"Harness assertions were not all recorded: {key}")

        start = 21 if case["mutate"] and case["coarseConflict"] else 6 if case["mutate"] else 5
        stride = 1 if case["coarseConflict"] else 4
        expected_registers = [start + slot * stride for slot in range(case["width"])]
        writes = row["retire"]["registerWrites"]
        require([write["archReg"] for write in writes] == expected_registers, f"Retire order/target mismatch: {key}")
        expected_value = OPCODE_RESULTS[case["opcode"]]
        require(all(write["vt"] == case["vt"] and write["value"] == expected_value for write in writes), f"Retire data mismatch: {key}")
        require(row["invalidatedAttempts"] is case["mutate"], f"Invalidation outcome mismatch: {key}")

        trace = row["cycleTrace"]
        require(trace, f"Missing cycle observations: {key}")
        cycle_observations += len(trace)
        for cycle in trace:
            phase_counts[cycle["phase"]] += 1
            decision = cycle["lastOwnerDecision"]
            require(decision["issued"] & ~decision["selected"] == 0, f"Issued mask escapes selection: {key}")
            if decision["sourceCurrent"] and decision["selected"]:
                decision_counts[(decision["selected"], decision["issued"], decision["reason"])] += 1
            if cycle["phase"] == "issue":
                require(cycle["retiredRegisterWrites"] == [], f"Retire happened before issue/execution: {key}")

    require(observed_keys == expected_keys, f"Scenario matrix incomplete: expected {len(expected_keys)}, got {len(observed_keys)}.")
    require(len(rows) == 960, f"Unexpected scenario count: {len(rows)}")
    require(cycle_observations == 6480, f"Unexpected cycle observation count: {cycle_observations}")

    directed = next(row for row in rows if row["scenario"] == {
        "shadowFrontendMode": "Off", "vt": 0, "width": 4, "primed": False,
        "mutate": False, "coarseConflict": True, "opcode": 39,
    })
    transitions = []
    for cycle in directed["cycleTrace"]:
        decision = cycle["lastOwnerDecision"]
        item = (decision["selected"], decision["issued"], decision["reason"])
        if decision["sourceCurrent"] and decision["selected"] and (not transitions or item != transitions[-1]):
            transitions.append(item)
    require(transitions[:3] == [
        (15, 1, "ResourceConflict"),
        (14, 2, "ResourceConflict"),
        (12, 12, "None"),
    ], f"Ordered prefix/suffix retry trace changed: {transitions}")

    report = {
        "schema": "circuitweave.packet-owner-runtime-independent-check/v1",
        "status": "PASS_TRACE_INVARIANTS_AND_DIRECTED_PREFIX_SUFFIX_RETRY",
        "modelHead": MODEL_HEAD,
        "goldenCommit": GOLDEN,
        "activeInputHashes": active_hashes,
        "modelAssemblySha256": model_assembly_hash,
        "runnerAssemblySha256": sha256(args.runner_assembly),
        "observationsSha256": sha256(args.observations),
        "scenarioCount": len(rows),
        "cycleObservationCount": cycle_observations,
        "phaseCounts": dict(sorted(phase_counts.items())),
        "decisionCounts": {f"selected={selected:x};issued={issued:x};reason={reason}": count for (selected, issued, reason), count in sorted(decision_counts.items())},
        "directedOrderedPrefixSuffixRetry": [
            {"selected": selected, "issued": issued, "reason": reason}
            for selected, issued, reason in transitions[:3]
        ],
        "limits": [
            "Software CPU pipeline steps, not a hardware clock/reset/stall model.",
            "No RTL comparison or Golden behavior equivalence.",
            "The active packet-owner files are absent from pinned Golden.",
        ],
    }
    args.receipt.parent.mkdir(parents=True, exist_ok=True)
    args.receipt.write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(report, ensure_ascii=False, separators=(",", ":")))


if __name__ == "__main__":
    main()
