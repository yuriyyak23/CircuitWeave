#!/usr/bin/env python3
"""Compare selected-store source bytes against the explicitly pinned Golden commit."""

from __future__ import annotations

import argparse
import hashlib
import json
import pathlib
import subprocess
from datetime import date


GOLDEN = "6946ccab9d888f7dae0a4d8e18480f436138acd9"
PATHS = [
    "HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/PostStageBIssuedAttempt.cs",
    "HybridCPU_ISE/CloseToHSL/Core/Pipeline/Stages/Memory/CPU_Core.PipelineExecution.Memory.cs",
    "HybridCPU_ISE/CloseToHSL/Core/Pipeline/Retire/Evidence/CPU_Core.PipelineExecution.Retire.cs",
    "HybridCPU_ISE/NonRTL/Processor/Memory/Processor.SelectedStoreBacking.cs",
    "HybridCPU_ISE/NonRTL/Processor/Memory/Processor.PagedSelectedStoreBacking.cs",
]


def git(git_dir: pathlib.Path, *args: str) -> bytes:
    return subprocess.check_output(["git", f"--git-dir={git_dir}", *args])


def sha256(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--model-root", type=pathlib.Path, required=True)
    parser.add_argument("--golden-git-dir", type=pathlib.Path, required=True)
    parser.add_argument("--output", type=pathlib.Path, required=True)
    args = parser.parse_args()

    golden_dir = args.golden_git_dir.resolve()
    model_root = args.model_root.resolve()
    commit = git(golden_dir, "rev-parse", f"{GOLDEN}^{{commit}}").decode().strip()
    tree = git(golden_dir, "show", "-s", "--format=%T", GOLDEN).decode().strip()
    if commit != GOLDEN:
        raise SystemExit(f"Pinned Golden resolved unexpectedly: {commit}")

    rows = []
    for relative in PATHS:
        active_path = model_root / pathlib.Path(relative)
        active_bytes = active_path.read_bytes() if active_path.is_file() else None
        exists = subprocess.run(
            ["git", f"--git-dir={golden_dir}", "cat-file", "-e", f"{GOLDEN}:{relative}"],
            stdout=subprocess.DEVNULL,
            stderr=subprocess.DEVNULL,
            check=False,
        ).returncode == 0
        golden_bytes = git(golden_dir, "show", f"{GOLDEN}:{relative}") if exists else None
        rows.append(
            {
                "path": relative,
                "goldenPresent": exists,
                "goldenSha256": sha256(golden_bytes) if golden_bytes is not None else None,
                "activePresent": active_bytes is not None,
                "activeSha256": sha256(active_bytes) if active_bytes is not None else None,
                "byteEqual": active_bytes == golden_bytes if active_bytes is not None and golden_bytes is not None else False,
            }
        )

    result = {
        "schema": "circuitweave.processor-pinned-golden-store-byte-comparison/v1",
        "date": date.today().isoformat(),
        "goldenCommit": commit,
        "goldenTree": tree,
        "goldenGitDir": str(golden_dir),
        "modelRoot": str(model_root),
        "modelHead": subprocess.check_output(["git", "-C", str(model_root), "rev-parse", "HEAD"], text=True).strip(),
        "modelDirtyStatusLineCount": len(
            subprocess.check_output(
                ["git", "-C", str(model_root), "status", "--porcelain=v1", "--untracked-files=all"], text=True
            ).splitlines()
        ),
        "comparison": rows,
        "limits": "Source-byte comparison only. No runtime execution or behavioral parity is implied.",
    }
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(result, indent=2))


if __name__ == "__main__":
    main()
