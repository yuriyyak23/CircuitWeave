#!/usr/bin/env python3
"""Cross-check the source-bounded packet-owner grant RTL against runtime observations."""
import hashlib
import json
import pathlib
import sys


def sha(path: pathlib.Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def git_blob_id(raw: bytes) -> str:
    return hashlib.sha1(f"blob {len(raw)}\0".encode("ascii") + raw).hexdigest()


def main() -> int:
    if len(sys.argv) != 2:
        raise SystemExit("usage: VerifyPacketOwnerPartialGrantEvidence.py <candidate-dir>")
    candidate = pathlib.Path(sys.argv[1]).resolve()
    root = candidate.parents[1]
    trace = root / "packet-owner-runtime-oracle-v1" / "observations.jsonl"
    sim_log = candidate / "iverilog-exhaustive.log"
    sim = sim_log.read_text(encoding="utf-8")
    if "PASS exhaustive 1,048,576 input combinations" not in sim:
        raise SystemExit("independent Icarus exhaustive result missing")
    provenance = json.loads((candidate / "candidate-provenance.json").read_text(encoding="utf-8"))
    hwir = json.loads((candidate / "packet-owner-partial-grant.hwir.json").read_text(encoding="utf-8"))
    module_origin = hwir["modules"][0]["origin"]
    for key in ("caller", "scheduler"):
        captured = provenance["capturedSources"][key]
        raw = (candidate / captured["path"]).read_bytes()
        if sha(candidate / captured["path"]) != captured["sha256"] or git_blob_id(raw) != captured["gitBlobId"]:
            raise SystemExit(f"captured {key} bytes do not match the source identity receipt")
    if module_origin["repository"] != "urn:circuitweave:dirty-source-capture:sha256:" + provenance["sourceHashes"]["caller"]:
        raise SystemExit("HWIR source origin is not the explicit dirty-source capture locator")
    if module_origin["commit"] != provenance["capturedSources"]["caller"]["gitBlobId"]:
        raise SystemExit("HWIR origin object ID is not the captured Git blob ID")

    total = checked = partial = 0
    mismatches = []
    for line_no, line in enumerate(trace.read_text(encoding="utf-8").splitlines(), 1):
        record = json.loads(line)
        total += 1
        if record["scenario"]["mutate"]:
            continue
        for cycle in record["cycleTrace"]:
            d = cycle["lastOwnerDecision"]
            if (not d["sourceCurrent"] or d["selected"] == 0 or
                    cycle["phase"] == "post-invalidation" or cycle["packet"]["pc"] != 0x1000):
                continue
            selected, issued, current = d["selected"], d["issued"], d["current"]
            admitted = issued != 0  # source contract: scheduler returns issuedWorkingMask != 0
            commit = admitted and not (selected & (1 << current) and not (issued & (1 << current)))
            rebuild = commit and issued != selected
            granted_sources = (~selected | issued) & 0xff
            expected_scalar = (selected & granted_sources) if rebuild else selected
            actual_scalar = cycle["packet"]["scalarIssueMask"]
            checked += 1
            partial += int(rebuild)
            if expected_scalar != actual_scalar:
                mismatches.append({"line": line_no, "selected": selected, "issued": issued,
                                   "current": current, "expected": expected_scalar,
                                   "actual": actual_scalar})
    if mismatches:
        raise SystemExit(json.dumps(mismatches[:5]))

    files = ["packet-owner-partial-grant.hwir.json", "packet-owner-partial-grant.mlir",
             "packet-owner-partial-grant.sv", "tb.sv", "iverilog-exhaustive.log"]
    receipt = {
        "schema": "circuitweave.packet-owner-partial-grant-independent-check/v1",
        "status": "INDEPENDENT_COMBINATIONAL_CHECK_PASS",
        "scope": "post-grant source-slot mask projection; no clock/reset/stall or architectural timing",
        "sourceOriginCheck": "pass; captured source SHA256 and Git blob IDs match HWIR content-addressed locator",
        "runtimeTrace": {"path": str(trace), "sha256": sha(trace), "scenarios": total,
                         "selectedSourceCurrentObservations": checked,
                         "partialRebuildObservations": partial, "scalarMaskMismatches": 0},
        "runtimeLimit": "ALU opcodes only; the trace exposes packet scalarIssueMask, not the caller's local selectedMask. General packet-kind equivalence is not asserted.",
        "rtlSimulation": {"simulator": "Icarus Verilog 14.0 (devel)",
                          "exhaustiveInputCombinations": 1048576,
                          "result": "PASS"},
        "artifacts": {name: sha(candidate / name) for name in files},
        "goldenParity": "not claimed; active packet-owner source is absent from pinned Golden",
        "notProven": ["physical clock/reset/enable/stall", "Stage A/B and scheduler admission policy",
                      "memory, replay, retire, trap", "Studio consumer behavior"]
    }
    output = candidate / "independent-check.json"
    output.write_text(json.dumps(receipt, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"status": receipt["status"], "scenarios": total,
                      "selectedSourceCurrentObservations": checked,
                      "partialRebuildObservations": partial, "mismatches": 0,
                      "receipt": str(output)}))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
