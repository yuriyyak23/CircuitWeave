#!/usr/bin/env python3
"""Capture source anchors for the pinned Golden SMT rank-tail contract audit."""
import argparse
import hashlib
import json
import subprocess
from pathlib import Path

GOLDEN = "6946ccab9d888f7dae0a4d8e18480f436138acd9"
FILES = {
    "admission": "HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/Admission/MicroOpScheduler.Admission.cs",
    "smt": "HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/Smt/MicroOpScheduler.SMT.cs",
    "assist": "HybridCPU_ISE/CloseToHSL/Core/Pipeline/Assist/Runtime/MicroOpScheduler.Assist.cs",
}


def sha(raw: bytes) -> str:
    return hashlib.sha256(raw).hexdigest()


def anchors(raw: bytes, needles: list[str], radius: int = 9) -> list[dict]:
    lines = raw.decode("utf-8-sig").splitlines()
    found = []
    occupied: set[int] = set()
    for needle in needles:
        hits = [i for i, line in enumerate(lines) if needle in line]
        if not hits:
            raise ValueError(f"Missing source anchor: {needle}")
        for hit in hits:
            start, end = max(0, hit - radius), min(len(lines), hit + radius + 1)
            key = (start, end)
            if any(i in occupied for i in range(start, end)):
                continue
            occupied.update(range(start, end))
            found.append({"anchor": needle, "lineStart": start + 1, "lineEnd": end,
                          "text": "\n".join(lines[start:end])})
    return found


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--golden-git-dir", type=Path, required=True)
    parser.add_argument("--model-root", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    git_dir = args.golden_git_dir.resolve()
    model_root = args.model_root.resolve()
    entries = []
    for key, rel in FILES.items():
        proc = subprocess.run(["git", f"--git-dir={git_dir}", "show", f"{GOLDEN}:{rel}"],
                              check=True, stdout=subprocess.PIPE, stderr=subprocess.PIPE)
        golden = proc.stdout
        active_path = model_root / rel.replace("/", "\\")
        active = active_path.read_bytes()
        blob = subprocess.run(["git", f"--git-dir={git_dir}", "rev-parse", f"{GOLDEN}:{rel}"],
                              check=True, stdout=subprocess.PIPE, text=True).stdout.strip()
        needles = {
            "admission": ["private void GetCreditRankedOrder", "ranked[count++] = vt;"],
            "smt": ["GetCreditRankedOrder(ownerVirtualThreadId, vtOrder);", "int vt = vtOrder[i];"],
            "assist": ["GetCreditRankedOrder(ownerVirtualThreadId, vtOrder);", "int vtId = vtOrder[orderIndex];"],
        }[key]
        entries.append({
            "key": key, "path": rel, "goldenBlob": blob,
            "goldenSha256": sha(golden), "activeSha256": sha(active),
            "goldenAnchors": anchors(golden, needles),
            "activeAnchors": anchors(active, needles),
        })
    result = {
        "schema": "circuitweave.scheduler-fourth-rank-source-audit/v1",
        "disposition": "contract-undefined-in-pinned-golden-and-selected-active-bytes",
        "goldenCommit": GOLDEN,
        "modelHead": subprocess.run(["git", "-C", str(model_root), "rev-parse", "HEAD"],
                                    check=True, capture_output=True, text=True).stdout.strip(),
        "modelTree": "dirty; activeSha256 fields identify selected working bytes",
        "finding": {
            "rankedOrderWriter": "GetCreditRankedOrder iterates SMT_WAYS, skips ownerVirtualThreadId and writes each remaining VT to ranked[count++]; with SMT_WAYS=4 this produces three entries and does not define rank4.",
            "smtConsumer": "CreditFairnessEnabled path calls the writer, then iterates i < SMT_WAYS and reads vtOrder[i] without a returned count or rank4 guard.",
            "assistConsumer": "CreditFairnessEnabled path calls the writer, then iterates orderIndex < SMT_WAYS and reads vtOrder[orderIndex] without a returned count or rank4 guard.",
            "scope": "Source behavior only. Does not establish intended rank4 semantics, runtime reachability, or RTL behavior.",
        },
        "sourceFiles": entries,
        "reproduction": f"python tools/ProjectReferenceAudit/AuditFourthRankContract.py --golden-git-dir {git_dir} --model-root {model_root} --output <new-file>",
    }
    output = args.output.resolve()
    output.parent.mkdir(parents=True, exist_ok=True)
    output.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"output": str(output), "goldenCommit": GOLDEN,
                      "files": [{"path": x["path"], "goldenSha256": x["goldenSha256"],
                                 "activeSha256": x["activeSha256"]} for x in entries]}, indent=2))


if __name__ == "__main__":
    main()
