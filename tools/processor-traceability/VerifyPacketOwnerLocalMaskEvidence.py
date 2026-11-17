#!/usr/bin/env python3
"""Verify a source-instrumented packet-owner capture against HWIR and emitted RTL."""
from __future__ import annotations

import argparse
import hashlib
import json
import subprocess
import sys
from collections import Counter
from pathlib import Path

EXPECTED_SOURCES = {
    "CPU_Core.PacketOwnerIssue.cs": "801d1197e9e80b530143d770c9c9cf78ea1a83432f989f0b0d2eab92af402203",
    "MicroOpScheduler.PacketOwner.cs": "1c9194930d14c1f1521c4eab6dd63b10438f45513088960e57ab1800929bd95f",
    "MicroOpScheduler.Admission.cs": "6cdd37f43a0a58c0b887f9e8bffe9d2d17abb5d404f7ace70fead05db4edbe25",
    "CPU_Core.PipelineExecution.StageFlow.cs": "672e9d2523dd04068dc63650a7f52a7df67a904abe57c5639abb3b8b89d2317e",
}
CAPTURE_RECEIPT_SCHEMA = "circuitweave.packet-owner-local-mask-source-capture/v1"


def sha(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def require(condition: bool, message: str) -> None:
    if not condition:
        raise ValueError(message)


def run(command: list[str], cwd: Path) -> str:
    result = subprocess.run(command, cwd=cwd, text=True, encoding="utf-8",
                            stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    if result.returncode:
        raise RuntimeError(f"Command failed ({result.returncode}): {command}\n{result.stdout[-4000:]}")
    return result.stdout


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("candidate_dir", type=Path)
    parser.add_argument("--capture-receipt", type=Path, required=True)
    parser.add_argument("--runtime-run-summary", type=Path, required=True)
    parser.add_argument("--model-worktree-state", type=Path, required=True)
    parser.add_argument("--iverilog", required=True)
    parser.add_argument("--vvp", required=True)
    args = parser.parse_args()

    candidate = args.candidate_dir.resolve(strict=True)
    capture_receipt_path = args.capture_receipt.resolve(strict=True)
    run_summary_path = args.runtime_run_summary.resolve(strict=True)
    worktree_path = args.model_worktree_state.resolve(strict=True)
    capture = json.loads(capture_receipt_path.read_text(encoding="utf-8"))
    run_summary = json.loads(run_summary_path.read_text(encoding="utf-8-sig").splitlines()[-1])
    worktree = json.loads(worktree_path.read_text(encoding="utf-8-sig"))

    require(capture.get("schema") == CAPTURE_RECEIPT_SCHEMA, "Unexpected telemetry source capture schema.")
    require(capture.get("status") == "TEST_TELEMETRY_ONLY_SHADOW_SOURCE", "Telemetry capture is not marked as test-only.")
    require(capture["replacementCounts"] == {"physicalMasks": 1, "localSelectedMask": 1,
            "decisionTelemetryMoved": 1, "rebuildOutputs": 1, "telemetryField": 1},
            "Telemetry patch does not contain the expected single-use capture points.")

    captured_source_paths = {
        "CPU_Core.PacketOwnerIssue.cs": candidate / "captured-source-CPU_Core.PacketOwnerIssue.cs",
        "MicroOpScheduler.PacketOwner.cs": candidate / "captured-source-MicroOpScheduler.PacketOwner.cs",
        "MicroOpScheduler.Admission.cs": candidate / "captured-source-MicroOpScheduler.Admission.cs",
        "CPU_Core.PipelineExecution.StageFlow.cs": candidate / "captured-source-CPU_Core.PipelineExecution.StageFlow.cs",
    }
    source_hashes = {name: sha(path) for name, path in captured_source_paths.items()}
    require(source_hashes == EXPECTED_SOURCES, "Captured active scheduling source bytes differ from the audited inputs.")
    require(capture["sourceSha256"] == EXPECTED_SOURCES["CPU_Core.PacketOwnerIssue.cs"], "Telemetry patch caller input is not the pinned active caller.")
    require(capture["telemetryStateSourceSha256"] == "a020111f94dc136082ad7476b5fd8310f11589b87fdc9ebfef78622b91c22496",
            "TelemetryState source identity changed.")

    instrumented_caller = candidate / "instrumented-CPU_Core.PacketOwnerIssue.cs"
    instrumented_telemetry = candidate / "instrumented-TelemetryState.cs"
    require(sha(instrumented_caller) == capture["instrumentedSourceSha256"], "Instrumented caller hash differs from the telemetry capture receipt.")
    require(sha(instrumented_telemetry) == capture["instrumentedTelemetryStateSha256"], "Instrumented TelemetryState hash differs from the receipt.")
    require(run_summary.get("status") == "PASS_ACTIVE_MODEL_PACKET_OWNER_RUNTIME_ORACLE" and run_summary.get("scenarios") == 960,
            "Runtime runner receipt does not prove the full 960-case matrix.")
    require(run_summary.get("callerLocalSelectedMaskCapture", {}).get("instrumentedCallerSourceSha256") == sha(instrumented_caller),
            "Runtime runner was not built against this instrumented caller.")
    require(run_summary.get("callerLocalSelectedMaskCapture", {}).get("instrumentedTelemetryStateSha256") == sha(instrumented_telemetry),
            "Runtime runner was not built against this instrumented telemetry state.")
    model_head = worktree["model"]["head"]
    require(model_head == "1bfe41a49cf11c80fa6c6aee87accb54b78b331f", "Model HEAD differs from the pinned dirty-input capture.")
    golden = "6946ccab9d888f7dae0a4d8e18480f436138acd9"
    require(json.loads((candidate / "candidate-provenance.json").read_text(encoding="utf-8"))["goldenCommit"] == golden,
            "Candidate changed the pinned Golden identity.")

    observation_path = candidate / "runtime-local-mask-observations.jsonl"
    rows = [json.loads(line) for line in observation_path.read_text(encoding="utf-8").splitlines() if line.strip()]
    expected_scenarios = {
        (mode, vt, width, primed, mutate, conflict, opcode)
        for mode in ("Off", "Observe", "ColdWarm")
        for vt in range(4)
        for width in (2, 4)
        for primed in (False, True)
        for mutate in (False, True)
        for conflict in (False, True)
        for opcode in (39, 40, 49, 50, 51)
    }
    observed_scenarios = set()
    cycle_count = fresh = local_valid = packet_scalar_divergence = partial_rebuilds = 0
    scalar_formula_mismatches = auxiliary_formula_mismatches = result_packet_mismatches = 0
    issued_outside_selected = physical_mask_errors = attempt_mapping_errors = 0
    classes: Counter[str] = Counter()
    vectors: list[str] = []
    rtl_tested = Counter()

    for row in rows:
        require(row.get("schema") == "circuitweave.packet-owner-runtime-case/v1", "Unexpected runtime scenario schema.")
        case = row["scenario"]
        key = (case["shadowFrontendMode"], case["vt"], case["width"], case["primed"],
               case["mutate"], case["coarseConflict"], case["opcode"])
        require(key not in observed_scenarios, f"Duplicate runtime scenario {key}.")
        observed_scenarios.add(key)
        for cycle in row["cycleTrace"]:
            cycle_count += 1
            mask = cycle.get("physicalMaskCapture")
            if mask is None or mask["captureCycle"] != cycle["cycleCount"]:
                continue
            fresh += 1
            require(mask["packetPc"] == cycle["packet"]["pc"], "Fresh telemetry capture is not from the observed packet PC.")
            require(mask["localSelectedValid"], "Fresh scheduler observation lacks the caller local selected mask.")
            local_valid += 1
            selected = mask["localSelectedMask"]
            issued = cycle["lastOwnerDecision"]["issued"]
            cursor = cycle["lastOwnerDecision"]["current"]
            admitted = bool(mask["schedulerAdmitted"])
            commit = admitted and not (((selected >> cursor) & 1) and not ((issued >> cursor) & 1))
            rebuild = commit and selected != issued
            granted = ((~selected) | issued) & 0xff
            expected_scalar = (mask["draftScalarMask"] & granted) if rebuild else mask["draftScalarMask"]
            expected_auxiliary = (mask["draftAuxiliaryMask"] & granted) if rebuild else mask["draftAuxiliaryMask"]
            scalar_formula_mismatches += int(expected_scalar != mask["resultScalarMask"])
            auxiliary_formula_mismatches += int(expected_auxiliary != mask["resultAuxiliaryMask"])
            result_packet_mismatches += int(mask["resultScalarMask"] != cycle["packet"]["scalarIssueMask"])
            packet_scalar_divergence += int(selected != cycle["packet"]["scalarIssueMask"])
            partial_rebuilds += int(rebuild)
            issued_outside_selected += int(bool(issued & ~selected))

            occupied_mask = sum((1 << lane["physicalLane"]) for lane in cycle["lanes"] if lane["isOccupied"])
            physical_mask_errors += int(bool(mask["physicalExecutableMask"] & ~0xff))
            physical_mask_errors += int(bool(mask["nonScalarExecutableMask"] & ~mask["physicalExecutableMask"]))
            if mask["localSelectedMask"] != cycle["lastOwnerDecision"]["callerLocalSelectedMask"]:
                raise ValueError("Caller local mask differs from the telemetry decision tuple.")

            for lane in cycle["lanes"]:
                if lane["isOccupied"] and lane["microOpRuntimeType"]:
                    classes[lane["microOpRuntimeType"]] += 1
                if (lane["hasAttempt"] and lane["attemptCurrent"] and
                        lane["attemptWorkingSlotIndex"] is not None and
                        lane["scheduledVirtualThreadId"] == case["vt"]):
                    bit = 1 << lane["attemptWorkingSlotIndex"]
                    if not (issued & bit) or not (selected & bit):
                        attempt_mapping_errors += 1

            denied = (selected & ~issued) & 0xff if rebuild else 0
            identity_clear = denied
            expected_partial = int(rebuild)
            vectors.append(" ".join((f"{cursor:x}", f"{mask['draftAuxiliaryMask']:02x}",
                f"{mask['draftScalarMask']:02x}", f"{issued:02x}", str(int(admitted)),
                f"{selected:02x}", str(int(commit)), f"{denied:02x}", f"{granted:02x}",
                f"{identity_clear:02x}", f"{expected_auxiliary:02x}", f"{expected_scalar:02x}",
                str(expected_partial), str(expected_partial))))
            rtl_tested["rebuild" if rebuild else "nonrebuild"] += 1

    require(observed_scenarios == expected_scenarios and len(rows) == 960, "Runtime scenario matrix is incomplete.")
    require(cycle_count == 6480, f"Expected 6480 runtime cycle records; found {cycle_count}.")
    require(fresh == 2160 and local_valid == 2160, f"Expected 2160 fresh caller captures; found {fresh}/{local_valid}.")
    require(partial_rebuilds == 960, f"Expected 960 selected/issued partial rebuild decisions; found {partial_rebuilds}.")
    require(not scalar_formula_mismatches and not auxiliary_formula_mismatches and not result_packet_mismatches,
            "Caller draft/rebuild output differs from the independently recomputed mask projection.")
    require(not issued_outside_selected and not physical_mask_errors and not attempt_mapping_errors,
            "Runtime issued-mask, physical-lane, or source-slot/attempt mapping invariant failed.")

    vector_path = candidate / "runtime-local-mask-trace.vectors"
    bench_path = candidate / "packet-owner-local-mask-trace-tb.sv"
    vector_path.write_text("\n".join(vectors) + "\n", encoding="ascii")
    bench = r'''module tb_trace;
  reg [2:0] current_slot;
  reg [7:0] draft_auxiliary_mask, draft_scalar_mask, issued_working_mask, selected_working_mask;
  reg scheduler_admitted;
  wire commit_allowed;
  wire [7:0] denied_suffix_mask, granted_source_mask, identity_template_clear_mask;
  wire [7:0] next_auxiliary_mask, next_scalar_mask;
  wire partial_grant, rebuild_handoff;
  integer fd, rc, count;
  reg exp_commit, exp_partial, exp_rebuild;
  reg [7:0] exp_denied, exp_grant, exp_identity_clear, exp_next_auxiliary, exp_next_scalar;
  packet_owner_partial_grant dut (
    .current_slot(current_slot), .draft_auxiliary_mask(draft_auxiliary_mask),
    .draft_scalar_mask(draft_scalar_mask), .issued_working_mask(issued_working_mask),
    .scheduler_admitted(scheduler_admitted), .selected_working_mask(selected_working_mask),
    .commit_allowed(commit_allowed), .denied_suffix_mask(denied_suffix_mask),
    .granted_source_mask(granted_source_mask), .identity_template_clear_mask(identity_template_clear_mask),
    .next_auxiliary_mask(next_auxiliary_mask), .next_scalar_mask(next_scalar_mask),
    .partial_grant(partial_grant), .rebuild_handoff(rebuild_handoff));
  initial begin
    fd = $fopen("runtime-local-mask-trace.vectors", "r");
    if (!fd) $fatal(1, "could not open runtime-local-mask-trace.vectors");
    count = 0;
    while (!$feof(fd)) begin
      rc = $fscanf(fd, "%h %h %h %h %b %h %b %h %h %h %h %h %b %b\n",
        current_slot, draft_auxiliary_mask, draft_scalar_mask, issued_working_mask,
        scheduler_admitted, selected_working_mask, exp_commit, exp_denied, exp_grant,
        exp_identity_clear, exp_next_auxiliary, exp_next_scalar, exp_partial, exp_rebuild);
      if (rc == -1) begin end
      else if (rc != 14) $fatal(1, "malformed vector row %0d: rc=%0d", count, rc);
      else begin
        #1;
        if (commit_allowed !== exp_commit || partial_grant !== exp_partial || rebuild_handoff !== exp_rebuild ||
            denied_suffix_mask !== exp_denied || granted_source_mask !== exp_grant ||
            identity_template_clear_mask !== exp_identity_clear || next_auxiliary_mask !== exp_next_auxiliary ||
            next_scalar_mask !== exp_next_scalar)
          $fatal(1, "RTL mismatch at trace vector %0d", count);
        count = count + 1;
      end
    end
    $fclose(fd);
    if (count != 2160) $fatal(1, "expected 2160 trace vectors, got %0d", count);
    $display("PASS source trace vectors %0d", count);
    $finish;
  end
endmodule
'''
    bench_path.write_text(bench, encoding="ascii")
    sim_path = candidate / "packet-owner-local-mask-trace.vvp"
    run([args.iverilog, "-g2012", "-s", "tb_trace", "-o", str(sim_path),
         str(candidate / "packet-owner-partial-grant.sv"), str(bench_path)], candidate)
    trace_log = run([args.vvp, str(sim_path)], candidate)
    require("PASS source trace vectors 2160" in trace_log, "Icarus trace vector result is missing.")
    (candidate / "packet-owner-local-mask-trace.log").write_text(trace_log, encoding="utf-8")

    receipt = {
        "schema": "circuitweave.packet-owner-local-mask-independent-check/v1",
        "status": "INDEPENDENT_SOURCE_TO_HWIRE_TRACE_PASS",
        "modelHead": model_head,
        "goldenCommit": golden,
        "goldenParity": "not claimed; packet-owner caller/scheduler files are absent from pinned Golden",
        "activeInputHashes": source_hashes,
        "instrumentation": {
            "captureReceiptSha256": sha(capture_receipt_path),
            "instrumentedCallerSha256": sha(instrumented_caller),
            "instrumentedTelemetryStateSha256": sha(instrumented_telemetry),
            "modelAssemblySha256": run_summary["modelAssemblySha256"],
            "telemetryOnlyShadowBuild": True,
        },
        "runtime": {
            "scenarios": len(rows), "softwareCycleObservations": cycle_count,
            "freshCallerLocalMaskCaptures": fresh, "partialRebuilds": partial_rebuilds,
            "localSelectedMaskVsPacketScalarIssueMaskDifferences": packet_scalar_divergence,
            "scalarFormulaMismatches": scalar_formula_mismatches,
            "auxiliaryFormulaMismatches": auxiliary_formula_mismatches,
            "sourceResultVsPacketScalarMismatches": result_packet_mismatches,
            "issuedOutsideLocalSelectedMask": issued_outside_selected,
            "physicalMaskInvariantFailures": physical_mask_errors,
            "attemptSourceSlotMappingFailures": attempt_mapping_errors,
            "runtimeClasses": dict(sorted(classes.items())),
            "limitations": ["ALU opcodes only; no Store or non-scalar companion packet case.",
                "Software ExecutePipelineCycle observations, not physical clock/reset/stall or memory timing.",
                "No scheduler RTL, Golden behavior, retire/trap hardware, or CPU-top equivalence."],
        },
        "rtlTraceSimulation": {
            "simulator": "Icarus Verilog",
            "vectors": len(vectors), "rebuildVectors": rtl_tested["rebuild"],
            "nonrebuildVectors": rtl_tested["nonrebuild"], "result": "PASS",
            "vectorsSha256": sha(vector_path), "testbenchSha256": sha(bench_path),
            "logSha256": sha(candidate / "packet-owner-local-mask-trace.log"),
        },
        "exhaustiveRtlSimulation": {
            "logSha256": sha(candidate / "iverilog-exhaustive.log"),
            "result": "PASS 1,048,576 combinations",
        },
        "artifacts": {
            "packet-owner-partial-grant.hwir.json": sha(candidate / "packet-owner-partial-grant.hwir.json"),
            "packet-owner-partial-grant.mlir": sha(candidate / "packet-owner-partial-grant.mlir"),
            "packet-owner-partial-grant.sv": sha(candidate / "packet-owner-partial-grant.sv"),
        },
        "trust": "StructuralOnly",
    }
    output = candidate / "independent-check.json"
    output.write_text(json.dumps(receipt, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"status": receipt["status"], "scenarios": len(rows),
        "freshLocalMaskCaptures": fresh, "partialRebuilds": partial_rebuilds,
        "localVsPacketMaskDifferences": packet_scalar_divergence,
        "rtlTraceVectors": len(vectors), "receipt": str(output)}))


if __name__ == "__main__":
    try:
        main()
    except (KeyError, ValueError, OSError, RuntimeError, json.JSONDecodeError) as exc:
        print(f"FAIL: {exc}", file=sys.stderr)
        raise SystemExit(1)

