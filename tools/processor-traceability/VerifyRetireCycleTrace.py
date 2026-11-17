#!/usr/bin/env python3
"""Independently check the bounded software-cycle retire trace and its pinned inputs."""
from __future__ import annotations

import argparse
import hashlib
import json
import pathlib
import subprocess
import os


def sha(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def git(git_dir: pathlib.Path, *args: str) -> bytes:
    return subprocess.check_output(["git", f"--git-dir={git_dir}", *args])


def raw_blobs(git_dir: pathlib.Path, oids: list[str]) -> dict[str, bytes]:
    proc = subprocess.run(
        ["git", f"--git-dir={git_dir}", "cat-file", "--batch"],
        input=("\n".join(oids) + "\n").encode(), capture_output=True, check=True,
    )
    result: dict[str, bytes] = {}
    offset = 0
    for requested in oids:
        end = proc.stdout.index(b"\n", offset)
        oid, kind, size_text = proc.stdout[offset:end].decode().split()
        size = int(size_text)
        offset = end + 1
        payload = proc.stdout[offset:offset + size]
        if len(payload) != size or proc.stdout[offset + size:offset + size + 1] != b"\n":
            raise ValueError(f"truncated Git blob response: {requested}")
        if kind != "blob" or oid != requested:
            raise ValueError(f"Git returned unexpected object for {requested}")
        result[requested] = payload
        offset += size + 1
    if offset != len(proc.stdout):
        raise ValueError("unexpected trailing bytes from git cat-file --batch")
    return result


def io_path(path: pathlib.Path) -> str:
    value = os.path.abspath(os.fspath(path))
    if os.name == "nt" and len(value) >= 248 and not value.startswith("\\\\?\\"):
        return "\\\\?\\" + value
    return value


def verify(artifact: pathlib.Path, model: pathlib.Path, golden_git: pathlib.Path) -> dict:
    manifest_path = artifact / "comparison.json"
    manifest = json.loads(manifest_path.read_text(encoding="utf-8-sig"))
    expected_commit = "6946ccab9d888f7dae0a4d8e18480f436138acd9"
    if manifest.get("goldenCommit") != expected_commit:
        raise ValueError("pinned Golden commit differs")
    if manifest.get("activeModelGitHead") != "1bfe41a49cf11c80fa6c6aee87accb54b78b331f":
        raise ValueError("active model HEAD differs")

    traces: dict[str, bytes] = {}
    parsed: dict[str, list[dict]] = {}
    for name in ("active", "golden"):
        path = artifact / f"{name}-trace.jsonl"
        data = path.read_bytes()
        expected_sha = manifest.get(f"{name}TraceSha256")
        if sha(data) != expected_sha:
            raise ValueError(f"{name} trace SHA differs from comparison receipt")
        rows = [json.loads(line) for line in data.splitlines() if line.strip()]
        if len(rows) != 13:
            raise ValueError(f"{name} trace has {len(rows)} observations, expected 13")
        traces[name], parsed[name] = data, rows
    if traces["active"] != traces["golden"]:
        raise ValueError("active and Golden traces are not byte-identical")
    if manifest.get("tracesEqual") is not True or manifest.get("scenarioCount") != 13:
        raise ValueError("comparison receipt does not report a 13-row match")

    for side in ("active", "golden"):
        suites = manifest["suiteCounts"][side]
        if sum(row["passed"] for row in suites.values()) != 17 or any(
            row["failed"] != 0 or row["passed"] != row["total"] for row in suites.values()
        ):
            raise ValueError(f"{side} selected suite receipts are not all green")

    # Revalidate every selected active worktree byte and every exact Golden Git blob.
    materialization_path = artifact / "golden-raw-blob-materialization.json"
    materialization_bytes = materialization_path.read_bytes()
    pinned = json.loads(materialization_bytes)
    materialization_receipt = manifest.get("pinnedGoldenMaterialization", {})
    if (
        pinned.get("schema") != "circuitweave.pinned-git-raw-blob-materialization/v1"
        or pinned.get("commit") != expected_commit
        or pinned.get("fileCount") != materialization_receipt.get("fileCount")
        or sha(materialization_bytes) != materialization_receipt.get("manifestSha256")
    ):
        raise ValueError("raw pinned-Golden materialization receipt differs")
    blob_map = raw_blobs(golden_git, [entry["blob"] for entry in pinned["files"]])
    for entry in pinned["files"]:
        raw_blob = blob_map[entry["blob"]]
        if len(raw_blob) != entry["bytes"] or sha(raw_blob) != entry["sha256"]:
            raise ValueError(f"raw Golden blob bytes differ from manifest: {entry['path']}")

    source_blob_map = raw_blobs(golden_git, [pin["goldenGitBlob"] for pin in manifest["sourcePins"]])
    for pin in manifest["sourcePins"]:
        rel = pathlib.PurePosixPath(pin["path"])
        active_path = model.joinpath(*rel.parts)
        active_bytes = active_path.read_bytes()
        if sha(active_bytes) != pin["activeSha256"]:
            raise ValueError(f"active source bytes are stale: {pin['path']}")
        golden_bytes = source_blob_map[pin["goldenGitBlob"]]
        blob = git(golden_git, "rev-parse", f"{expected_commit}:{pin['path']}").decode().strip()
        if blob != pin["goldenGitBlob"] or sha(golden_bytes) != pin["goldenMaterializedSha256"]:
            raise ValueError(f"pinned Golden source bytes are stale: {pin['path']}")

    sequence_rows = parsed["active"]
    matches = [row for row in sequence_rows if row.get("scenario") == "retire-cycle-state-sequence"]
    if len(matches) != 1:
        raise ValueError("missing or duplicate retire-cycle sequence")
    actual = matches[0]["observations"]
    names = [
        "execution-start",
        "after-execute-pipeline-cycle-mainline-writeback",
        "after-explicit-memory-wait-stall",
        "after-replay-flush",
        "after-execution-start-reset",
    ]
    if [row.get("scenario") for row in actual] != names:
        raise ValueError("retire-cycle sequence ordering differs")

    # Independent transition model for this exact test-staged sequence.
    common = {
        "enabled": True,
        "stallReason": "None",
        "memoryStalls": 0,
        "instructionsRetired": 0,
        "scalarLanesRetired": 0,
        "retireCycles": 0,
        "wbValid": False,
        "exValid": False,
        "memValid": False,
    }
    expected = []

    def sample(name: str, **state: object) -> None:
        row = dict(common)
        row.update(state)
        row["scenario"] = name
        expected.append(row)

    sample(names[0], stalled=False, cycle=0, stallCycles=0, committedPc=0x7000, livePc=0x7000, r7=0)
    sample(names[1], stalled=False, cycle=1, stallCycles=0, instructionsRetired=1,
           scalarLanesRetired=1, retireCycles=1, committedPc=0x7000, livePc=0x7000, r7=0xABCD)
    # TestStageFullCycle... calls PrepareExecutionStart(0x6400) before seeding EX.
    sample(names[2], stalled=True, stallReason="MemoryWait", cycle=1, stallCycles=1,
           memoryStalls=1, exValid=True, committedPc=0x6400, livePc=0x6400, r7=0xABCD)
    # Replay flush clears stage/stall but preserves software cycle counters and architectural r7.
    sample(names[3], stalled=False, cycle=1, stallCycles=1, memoryStalls=1,
           committedPc=0x6400, livePc=0x6400, r7=0xABCD)
    # PrepareExecutionStart resets software telemetry, not architectural register state.
    sample(names[4], stalled=False, cycle=0, stallCycles=0, committedPc=0x8000,
           livePc=0x8000, r7=0xABCD)

    fields = sorted(set().union(*(row.keys() for row in expected)))
    for index, (want, got) in enumerate(zip(expected, actual, strict=True)):
        for field in fields:
            if got.get(field) != want.get(field):
                raise ValueError(f"independent transition mismatch at step {index} field {field}: {got.get(field)!r} != {want.get(field)!r}")

    return {
        "schema": "circuitweave.processor-retire-cycle-independent-runtime-check/v1",
        "status": "PASS_INDEPENDENT_SOFTWARE_CYCLE_TRANSITION_AND_ACTIVE_GOLDEN_PROVENANCE",
        "activeTraceSha256": sha(traces["active"]),
        "goldenTraceSha256": sha(traces["golden"]),
        "traceRows": 13,
        "modeledSequenceSteps": len(actual),
        "sourcePinsRevalidated": len(manifest["sourcePins"]),
        "perSideSelectedTests": 17,
        "goldenCommit": expected_commit,
        "activeModelHead": manifest["activeModelGitHead"],
        "limits": [
            "software ExecutePipelineCycle semantics only; no physical clock/reset",
            "WB lane and memory-wait stall are test-staged; no fetched architectural instruction or memory handshake",
            "replay flush is observed but the operation is not re-executed",
            "no HWIR/RTL state implementation or CPU architectural equivalence",
        ],
    }


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--artifact-root", required=True, type=pathlib.Path)
    parser.add_argument("--model-root", required=True, type=pathlib.Path)
    parser.add_argument("--golden-git-dir", required=True, type=pathlib.Path)
    parser.add_argument("--output", required=True, type=pathlib.Path)
    args = parser.parse_args()
    report = verify(args.artifact_root, args.model_root, args.golden_git_dir)
    args.output.parent.mkdir(parents=True, exist_ok=True)
    if args.output.exists():
        raise SystemExit(f"refusing existing output: {args.output}")
    args.output.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(report, indent=2))


if __name__ == "__main__":
    main()
