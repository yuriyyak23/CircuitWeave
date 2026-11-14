"""Project a byte-pinned semantic inventory into a conservative per-symbol stage matrix.

Path observations are labels, not architectural qualification. No symbol is promoted
to HWIR or Verified without an independently supplied, validated evidence mapping.
"""
import argparse
import hashlib
import json
from pathlib import Path


def digest(data):
    return hashlib.sha256(data).hexdigest()


def project(raw):
    inventory = json.loads(raw)
    if inventory.get("schema") != "hardwarebridge.semantic-inventory/v1":
        raise ValueError("unsupported semantic inventory schema")
    rows = []
    seen = set()
    for item in inventory["types"]:
        identity = item["assembly"] + "::" + item["symbol"]
        if identity in seen:
            raise ValueError("duplicate assembly-qualified symbol: " + identity)
        seen.add(identity)
        declarations = item.get("declarations", [])
        paths = [str(d.get("location", d).get("file", "")).replace("\\", "/") for d in declarations]
        observations = []
        for label, markers in {
            "test-path": ("/tests/", "/testsupport/"),
            "legacy-path": ("/legacy/",),
            "generated-path": ("/obj/", ".g.cs"),
            "host-path": ("/diagnostics/", "/telemetry/"),
        }.items():
            if any(marker in path.lower() for path in paths for marker in markers):
                observations.append(label)
        rows.append({
            "id": identity, "symbol": item["symbol"], "assembly": item["assembly"],
            "kind": item["kind"], "containingType": item.get("containingType"),
            "declarations": declarations, "attributes": item.get("attributes", []),
            "dependencies": item.get("dependencies", []),
            "memberIds": [m["id"] for m in item.get("members", [])],
            "role": "unclassified", "pathObservations": observations,
            "conditionalScope": "active-under-recorded-defines; excluded branches not inventoried",
            "stages": {"inventory": "observed-unqualified", "hwir": "not-mapped",
                       "rtl": "not-mapped", "simulation": "not-mapped",
                       "independentVerification": "not-established"},
            "diagnostic": "PROCESSOR_SYMBOL_NOT_ELABORATED",
            "conditionToResolve": "Resolve architectural role and dependency closure; supply source-bound HWIR mapping. Stateful symbols additionally require clock/reset/enable, stall, handshake, RAM and replay contracts plus independent traces.",
        })
    return {"schema": "circuitweave.processor-stage-matrix/v1",
            "disposition": "incomplete-unqualified", "inventorySha256": digest(raw),
            "configuration": inventory["configuration"], "defines": inventory["defines"],
            "projectGraphSha256": inventory.get("projectGraphSha256"),
            "diagnostics": inventory.get("diagnostics", []),
            "limitations": ["No RTL or CPU equivalence claim.",
                "Not-mapped does not assert absence of isolated method candidates.",
                "Path observations do not establish host-only/test/generated roles.",
                "Exact target-time references and full generator execution require separate evidence."],
            "symbolCount": len(rows), "symbols": sorted(rows, key=lambda r: r["id"])}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("inventory", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    matrix = project(args.inventory.read_bytes())
    with args.output.open("x", encoding="utf-8") as stream:
        json.dump(matrix, stream, ensure_ascii=False, indent=2)
    print(f"{matrix['symbolCount']} source-only rows; no hardware qualification")
