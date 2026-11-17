#!/usr/bin/env python3
"""Independent source/vector/artifact check for the coarse-memory conflict RTL slice."""
import argparse
import hashlib
import json
import re
from pathlib import Path

PIN = "24b1170ccf39102cd7eaa288c33fbbeb55669fd5d09bf2c681b0020467125514"


def sha(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main() -> None:
    p = argparse.ArgumentParser()
    p.add_argument("--candidate", type=Path, required=True)
    p.add_argument("--active-source", type=Path, required=True)
    p.add_argument("--out", type=Path, required=True)
    a = p.parse_args()
    src = a.active_source.read_bytes()
    assert sha(a.active_source) == PIN, "Active source input bytes drifted."
    text = re.sub(rb"\s+", b"", src)
    assert b"if(!left.IsMemoryOp||!right.IsMemoryOp)returnfalse;" in text
    assert b"if(left.MemoryBankIntent<0||right.MemoryBankIntent<0)returntrue;" in text
    assert b"returnleft.MemoryBankIntent==right.MemoryBankIntent;" in text
    vectors_path = a.candidate / "vectors.json"
    vectors = json.loads(vectors_path.read_text(encoding="utf-8"))
    for row in vectors:
        expected = row["leftMemory"] and row["rightMemory"] and (
            row["leftBankIntent"] < 0
            or row["rightBankIntent"] < 0
            or row["leftBankIntent"] == row["rightBankIntent"]
        )
        assert row["expectedConflict"] is expected, row
    expected_count = 4 * 7 * 7
    assert len(vectors) == expected_count
    sim = (a.candidate / "simulation.log").read_text(encoding="utf-8")
    assert f"PASS vectors={expected_count}" in sim
    files = [
        "coarse-memory-conflict.hwir.json",
        "coarse-memory-conflict.mlir",
        "coarse-memory-conflict.sv",
        "coarse-memory-conflict.tb.sv",
        "vectors.json",
        "simulation.log",
    ]
    result = {
        "schema": "circuitweave.coarse-memory-conflict-independent-check/v1",
        "status": "INDEPENDENT_SOURCE_AND_RTL_CLASSIFIER_PASS",
        "sourceSha256": PIN,
        "candidateFiles": {name: sha(a.candidate / name) for name in files},
        "simulatedVectors": len(vectors),
        "domain": "two memory flags × signed int boundary representatives {int.MinValue,-2,-1,0,1,7,int.MaxValue} per bank intent",
        "sourceContract": "both slots must be memory; conflicting iff either bank intent is negative/unknown or both nonnegative intents match",
        "trust": "independent finite simulation of the exact combinational classifier only; no memory writes, bank/address derivation, arbitration, latency, cycle state, paired owner admission, or Golden equivalence",
    }
    a.out.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"status": result["status"], "vectors": len(vectors), "out": str(a.out)}))


if __name__ == "__main__":
    main()
