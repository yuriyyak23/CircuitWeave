#!/usr/bin/env python3
"""Verify Studio captured-source bytes against a current working tree and inventory."""
import argparse
import base64
import hashlib
import json
from pathlib import Path


def sha(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--inventory", type=Path, required=True)
    ap.add_argument("--captured-sources", type=Path, required=True)
    ap.add_argument("--out", type=Path, required=True)
    a = ap.parse_args()
    inventory_bytes = a.inventory.read_bytes()
    captured_bytes = a.captured_sources.read_bytes()
    inventory = json.loads(inventory_bytes)
    captured = json.loads(captured_bytes)
    inv_by_path = {str(Path(row["path"]).resolve()).casefold(): row
                   for row in inventory["capturedSourceFiles"]}
    mismatches: list[dict[str, str]] = []
    for row in captured["files"]:
        path = Path(row["path"])
        key = str(path.resolve()).casefold()
        raw = base64.b64decode(row["bytes"], validate=True)
        captured_hash = sha(raw)
        inv = inv_by_path.get(key)
        if inv is None:
            mismatches.append({"path": row["path"], "reason": "missing from inventory"})
            continue
        if captured_hash != inv["sha256"] or len(raw) != inv["length"]:
            mismatches.append({"path": row["path"], "reason": "captured text differs from inventory hash/length"})
            continue
        if not path.is_file():
            mismatches.append({"path": row["path"], "reason": "current source file missing"})
            continue
        current = path.read_bytes()
        if current != raw:
            mismatches.append({"path": row["path"], "reason": "current working-tree bytes differ"})
    captured_paths = {str(Path(row["path"]).resolve()).casefold() for row in captured["files"]}
    inventory_only = sorted(set(inv_by_path) - captured_paths)
    mismatches.extend({"path": value, "reason": "inventory source lacks captured bytes"} for value in inventory_only)
    result = {
        "schema": "circuitweave.captured-source-snapshot-byte-check/v1",
        "status": "PASS_ALL_CAPTURED_SOURCE_BYTES_MATCH_CURRENT_WORKTREE" if not mismatches else "FAIL_CAPTURED_SOURCE_BYTE_DRIFT",
        "sourceInventoryDisposition": inventory.get("disposition"),
        "sourceInventorySha256": sha(inventory_bytes),
        "capturedSourcesSha256": sha(captured_bytes),
        "inventoryFiles": len(inv_by_path),
        "capturedFiles": len(captured["files"]),
        "byteMatchedCurrentFiles": len(captured["files"]) - sum(m["reason"] == "current working-tree bytes differ" for m in mismatches),
        "mismatchCount": len(mismatches),
        "mismatches": mismatches,
        "scope": "Captured source files only. This does not qualify project closure, generated outputs, compiler options, or semantic completeness.",
    }
    a.out.parent.mkdir(parents=True, exist_ok=True)
    a.out.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"status": result["status"], "matched": result["byteMatchedCurrentFiles"], "mismatches": result["mismatchCount"], "out": str(a.out)}))
    if mismatches:
        raise SystemExit(1)


if __name__ == "__main__":
    main()
