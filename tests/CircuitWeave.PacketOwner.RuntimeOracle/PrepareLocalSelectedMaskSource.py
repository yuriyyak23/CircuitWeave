#!/usr/bin/env python3
"""Create content-pinned, telemetry-only shadow sources under Producer artifacts."""
from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path


CALLER_EXPECTED = "801d1197e9e80b530143d770c9c9cf78ea1a83432f989f0b0d2eab92af402203"
TELEMETRY_EXPECTED = "a020111f94dc136082ad7476b5fd8310f11589b87fdc9ebfef78622b91c22496"
MASK_LOOP = (
    b"                for (byte lane = 0; lane < Core.BundleMetadata.BundleSlotCount; lane++)\n"
    b"                    if (ShouldMaterializeIssuePacketLane(packet, lane, nonScalar))\n"
    b"                        executable |= (byte)(1 << lane);"
)
MASK_LOOP_REPLACEMENT = MASK_LOOP + (
    b"\n#if TESTING\n"
    b"                Runtime.Telemetry.TestLastPacketOwnerMasks = (nonScalar, executable, 0, Runtime.Telemetry.CycleCount, packet.PC, false, pipeIDAdmissionDecisionDraft.ScalarIssueMask, pipeIDAdmissionDecisionDraft.AuxiliaryReservationMask, pipeIDAdmissionDecisionDraft.ScalarIssueMask, pipeIDAdmissionDecisionDraft.AuxiliaryReservationMask);\n"
    b"#endif"
)
ORIGINAL_DECISION_TELEMETRY = (
    b"#if TESTING\n"
    b"                TestLastPacketOwnerDecision = (packet.ScalarIssueMask, issuedMask, reason, packet.UnmappedSelectedSlotMask,\n"
    b"                    pipeID.SlotIndex, IsFetchedDecodeContextCurrent());\n"
    b"#endif"
)
SCHEDULER_ADMISSION = (
    b"                bool admitted = scheduler.TryIssuePacketOwnerScalars(packet, selected, executable, ReadActiveVirtualThreadId(), pipeID.SlotIndex, boundMemory, out TypedSlotRejectReason reason, out byte issuedMask);"
)
SCHEDULER_ADMISSION_REPLACEMENT = SCHEDULER_ADMISSION + (
    b"\n#if TESTING\n"
    b"                byte observedLocalSelectedMask = 0;\n"
    b"                foreach (WorkingBundleEntry entry in selected) observedLocalSelectedMask |= (byte)(1 << entry.WorkingSlotId.Value);\n"
    b"                Runtime.Telemetry.TestLastPacketOwnerMasks = (nonScalar, executable, observedLocalSelectedMask, Runtime.Telemetry.CycleCount, packet.PC, true, pipeIDAdmissionDecisionDraft.ScalarIssueMask, pipeIDAdmissionDecisionDraft.AuxiliaryReservationMask, pipeIDAdmissionDecisionDraft.ScalarIssueMask, pipeIDAdmissionDecisionDraft.AuxiliaryReservationMask);\n"
    b"                Runtime.Telemetry.TestLastPacketOwnerAdmitted = admitted;\n"
    b"                TestLastPacketOwnerDecision = (observedLocalSelectedMask, issuedMask, reason, packet.UnmappedSelectedSlotMask,\n"
    b"                    pipeID.SlotIndex, IsFetchedDecodeContextCurrent());\n"
    b"#endif"
)
REBUILD_HANDOFF = (
    b"                    RebuildPacketOwnerHandoff(slots,\n"
    b"                        (byte)(pipeIDAdmissionDecisionDraft.ScalarIssueMask & grantedSources),\n"
    b"                        (byte)(pipeIDAdmissionDecisionDraft.AuxiliaryReservationMask & grantedSources));"
)
REBUILD_HANDOFF_REPLACEMENT = REBUILD_HANDOFF + (
    b"\n#if TESTING\n"
    b"                    var packetOwnerMasks = Runtime.Telemetry.TestLastPacketOwnerMasks;\n"
    b"                    Runtime.Telemetry.TestLastPacketOwnerMasks = (packetOwnerMasks.NonScalarExecutable, packetOwnerMasks.PhysicalExecutable, packetOwnerMasks.LocalSelected, packetOwnerMasks.CaptureCycle, packetOwnerMasks.PacketPc, packetOwnerMasks.LocalSelectedValid, packetOwnerMasks.DraftScalarMask, packetOwnerMasks.DraftAuxiliaryMask, pipeIDAdmissionDecisionDraft.ScalarIssueMask, pipeIDAdmissionDecisionDraft.AuxiliaryReservationMask);\n"
    b"#endif"
)
TELEMETRY_FIELD = (
    b"    internal (byte Selected, byte Issued, TypedSlotRejectReason Reason, byte Unmapped, byte Current, bool SourceCurrent) TestLastPacketOwnerDecision;"
)
TELEMETRY_FIELD_REPLACEMENT = TELEMETRY_FIELD + (
    b"\n    internal (byte NonScalarExecutable, byte PhysicalExecutable, byte LocalSelected, ulong CaptureCycle, ulong PacketPc, bool LocalSelectedValid, byte DraftScalarMask, byte DraftAuxiliaryMask, byte ResultScalarMask, byte ResultAuxiliaryMask) TestLastPacketOwnerMasks;"
    b"\n    internal bool TestLastPacketOwnerAdmitted;"
)


def sha(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--source", type=Path, required=True)
    parser.add_argument("--telemetry-source", type=Path, required=True)
    parser.add_argument("--caller-output", type=Path, required=True)
    parser.add_argument("--telemetry-output", type=Path, required=True)
    parser.add_argument("--receipt", type=Path, required=True)
    args = parser.parse_args()

    source = args.source.resolve(strict=True)
    telemetry_source = args.telemetry_source.resolve(strict=True)
    caller_output = args.caller_output.resolve()
    telemetry_output = args.telemetry_output.resolve()
    receipt = args.receipt.resolve()
    data = source.read_bytes()
    actual = sha(data)
    if actual.lower() != CALLER_EXPECTED:
        raise SystemExit(f"Caller SHA256 mismatch: expected {CALLER_EXPECTED}, got {actual}")
    telemetry_data = telemetry_source.read_bytes()
    telemetry_actual = sha(telemetry_data)
    if telemetry_actual.lower() != TELEMETRY_EXPECTED:
        raise SystemExit(f"TelemetryState SHA256 mismatch: expected {TELEMETRY_EXPECTED}, got {telemetry_actual}")
    if data.count(MASK_LOOP) != 1 or data.count(ORIGINAL_DECISION_TELEMETRY) != 1 or data.count(SCHEDULER_ADMISSION) != 1 or data.count(REBUILD_HANDOFF) != 1:
        raise SystemExit("Expected unique physical executable loop, decision telemetry, scheduler call, and rebuild handoff")
    if telemetry_data.count(TELEMETRY_FIELD) != 1:
        raise SystemExit("Expected unique TESTING packet-owner telemetry field")
    if any(path.exists() for path in (caller_output, telemetry_output, receipt)):
        raise SystemExit("Refusing to overwrite an existing immutable capture output")
    caller_patched = (data.replace(MASK_LOOP, MASK_LOOP_REPLACEMENT)
                      .replace(ORIGINAL_DECISION_TELEMETRY, b"")
                      .replace(SCHEDULER_ADMISSION, SCHEDULER_ADMISSION_REPLACEMENT)
                      .replace(REBUILD_HANDOFF, REBUILD_HANDOFF_REPLACEMENT))
    telemetry_patched = telemetry_data.replace(TELEMETRY_FIELD, TELEMETRY_FIELD_REPLACEMENT)
    caller_output.parent.mkdir(parents=True, exist_ok=True)
    receipt.parent.mkdir(parents=True, exist_ok=True)
    caller_output.write_bytes(caller_patched)
    telemetry_output.write_bytes(telemetry_patched)
    receipt.write_text(json.dumps({
        "schema": "circuitweave.packet-owner-local-mask-source-capture/v1",
        "status": "TEST_TELEMETRY_ONLY_SHADOW_SOURCE",
        "sourcePath": str(source),
        "sourceSha256": actual,
        "instrumentedSourcePath": str(caller_output),
        "instrumentedSourceSha256": sha(caller_patched),
        "telemetryStateSourcePath": str(telemetry_source),
        "telemetryStateSourceSha256": telemetry_actual,
        "instrumentedTelemetryStatePath": str(telemetry_output),
        "instrumentedTelemetryStateSha256": sha(telemetry_patched),
        "replacementCounts": {"physicalMasks": 1, "localSelectedMask": 1, "decisionTelemetryMoved": 1, "rebuildOutputs": 1, "telemetryField": 1},
        "meaning": "Under TESTING only, capture physical executable masks, actual local selected entries and pre-rebuild draft masks around scheduler admission; record the live decision draft after the source partial rebuild. The original decision telemetry write is replaced. No issue, admission, or retire control logic changes."
    }, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"status": "PASS", "callerSourceSha256": actual,
                      "instrumentedCallerSha256": sha(caller_patched),
                      "telemetryStateSourceSha256": telemetry_actual,
                      "instrumentedTelemetryStateSha256": sha(telemetry_patched),
                      "replacementCounts": {"physicalMasks": 1, "localSelectedMask": 1, "decisionTelemetryMoved": 1, "rebuildOutputs": 1, "telemetryField": 1}}))


if __name__ == "__main__":
    main()
