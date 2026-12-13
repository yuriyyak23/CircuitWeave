#!/usr/bin/env python3
"""Verify a frozen synthetic ALU run directory against its external run.json pin."""

from __future__ import annotations

import argparse
import hashlib
import json
import re
import sys
from pathlib import Path, PurePosixPath
from typing import Any


SHA256_RE = re.compile(r"^[0-9a-f]{64}$")
TOP = "synthetic_selected_carry_alu"


class InventoryError(Exception):
    pass


def fail(message: str) -> None:
    raise InventoryError(message)


def read_json(path: Path) -> dict[str, Any]:
    try:
        value = json.loads(path.read_text(encoding="utf-8"))
    except (OSError, UnicodeError, json.JSONDecodeError) as exc:
        fail(f"Cannot read JSON {path.name}: {exc}")
    if not isinstance(value, dict):
        fail(f"Expected a JSON object in {path.name}.")
    return value


def sha256(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def require_sha(value: Any, label: str) -> str:
    if not isinstance(value, str) or not SHA256_RE.fullmatch(value):
        fail(f"{label} is not a lowercase SHA-256 digest.")
    return value


def relative_inventory_path(name: Any) -> PurePosixPath:
    if not isinstance(name, str) or not name:
        fail("Inventory contains an empty or non-string file path.")
    path = PurePosixPath(name)
    if path.is_absolute() or any(part in ("", ".", "..") for part in path.parts):
        fail(f"Unsafe inventory path: {name!r}.")
    if "\\" in name or ":" in name:
        fail(f"Inventory paths must be relative POSIX paths: {name!r}.")
    return path


def pin_matches(data: bytes, pin: Any, label: str) -> None:
    if not isinstance(pin, dict):
        fail(f"Missing byte pin for {label}.")
    expected_bytes = pin.get("bytes")
    expected_sha = require_sha(pin.get("sha256"), f"{label}.sha256")
    if not isinstance(expected_bytes, int) or isinstance(expected_bytes, bool) or expected_bytes < 0:
        fail(f"{label}.bytes is not a nonnegative integer.")
    if len(data) != expected_bytes or sha256(data) != expected_sha:
        fail(f"Byte length or SHA-256 mismatch for {label}.")


def verify_inventory(root: Path, run_sha: str) -> dict[str, Any]:
    run_path = root / "run.json"
    if not run_path.is_file() or run_path.is_symlink():
        fail("run.json is missing or is a symbolic link.")
    run_bytes = run_path.read_bytes()
    actual_run_sha = sha256(run_bytes)
    if actual_run_sha != run_sha:
        fail(f"External run.json SHA mismatch: expected {run_sha}, got {actual_run_sha}.")
    run = read_json(run_path)

    inventory = run.get("inventory")
    if not isinstance(inventory, dict) or not inventory:
        fail("run.json inventory must be a nonempty object.")

    verified: dict[str, bytes] = {}
    for raw_name, pin in inventory.items():
        rel = relative_inventory_path(raw_name)
        candidate = root.joinpath(*rel.parts)
        try:
            resolved = candidate.resolve(strict=True)
            resolved.relative_to(root.resolve(strict=True))
        except (OSError, ValueError) as exc:
            fail(f"Inventory path is missing or escapes the run directory: {raw_name}: {exc}")
        if candidate.is_symlink() or not resolved.is_file():
            fail(f"Inventory entry is not a regular file: {raw_name}.")
        data = resolved.read_bytes()
        pin_matches(data, pin, raw_name)
        verified[raw_name] = data

    disk_files: set[str] = set()
    for candidate in root.rglob("*"):
        if candidate.is_symlink():
            fail(f"Symbolic link found in run directory: {candidate.relative_to(root)}.")
        if candidate.is_file():
            disk_files.add(candidate.relative_to(root).as_posix())
    expected_files = set(verified) | {"run.json"}
    if disk_files != expected_files:
        extra = sorted(disk_files - expected_files)
        missing = sorted(expected_files - disk_files)
        fail(f"Directory and inventory file sets differ. Uninventoried={extra}; missing={missing}.")

    for required in ("request.json", "toolbridge-candidate-receipt.json", "emitter.json", "simulator.json"):
        if required not in verified:
            fail(f"Inventory is missing required file {required}.")

    request_bytes = verified["request.json"]
    request = read_json(root / "request.json")
    receipt = read_json(root / "toolbridge-candidate-receipt.json")
    emitter = read_json(root / "emitter.json")
    simulator = read_json(root / "simulator.json")

    request_sha = sha256(request_bytes)
    request_meta = inventory["request.json"]
    if request_meta.get("bytes") != len(request_bytes) or request_meta.get("sha256") != request_sha:
        fail("request.json inventory pin does not match its actual bytes.")
    if run.get("requestSha256") != request_sha or receipt.get("requestSha256") != request_sha:
        fail("Request SHA does not agree across run.json, request.json, and the ToolBridge receipt.")

    run_id = run.get("id")
    if not isinstance(run_id, str) or not run_id:
        fail("run.json has no run id.")
    if request.get("id") != run_id or receipt.get("runId") != run_id:
        fail("Run id differs across run.json, request.json, and the ToolBridge receipt.")
    if request.get("top") != TOP or run.get("top") != TOP:
        fail(f"Expected top module {TOP!r} in request and run metadata.")

    requested_modes = (run.get("requestedMode"), request.get("requestedMode"), receipt.get("requestedMode"),
                       emitter.get("requestedMode"), simulator.get("requestedMode"))
    if any(value != requested_modes[0] for value in requested_modes[1:]) or requested_modes[0] != "Prototype":
        fail("requestedMode does not consistently remain Prototype across run, request, receipt, and profiles.")
    effective_modes = (run.get("effectiveMode"), receipt.get("effectiveMode"), emitter.get("effectiveMode"),
                       simulator.get("effectiveMode"))
    if any(value != effective_modes[0] for value in effective_modes[1:]) or effective_modes[0] != "Prototype":
        fail("effectiveMode does not consistently remain Prototype across run, receipt, and profiles.")
    if run.get("scope") != request.get("scope") or run.get("scope") != "SyntheticOnly":
        fail("SyntheticOnly scope differs between run and request.")
    if run.get("qualification") != "CandidateOnly" or receipt.get("qualification") != "CandidateOnly":
        fail("Qualification status must remain CandidateOnly.")
    if run.get("admission") != "NotAdmitted":
        fail("The synthetic run must remain NotAdmitted.")
    if run.get("invocationSha256") != receipt.get("invocationSha256"):
        fail("Invocation SHA differs between run and receipt.")

    def request_file_pin(field: str, inventory_name: str) -> None:
        if inventory_name not in verified:
            fail(f"Request references absent inventory file {inventory_name}.")
        pin_matches(verified[inventory_name], request.get(field), f"request.{field}")

    for field, inventory_name in (
        ("source", "alu-source.cs.txt"),
        ("symbol", "alu-symbol.txt"),
        ("canonicalHwir", "canonical.hwir.json"),
        ("mlir", "design.mlir"),
        ("bench", "synthetic_alu_tb.sv"),
        ("vectors", "alu-vectors.hex"),
    ):
        request_file_pin(field, inventory_name)

    # Bind the receipt's source lineage to the actual request pins and payload files.
    source_pin = request.get("source")
    symbol_pin = request.get("symbol")
    mlir_pin = request.get("mlir")
    if not isinstance(source_pin, dict) or not isinstance(symbol_pin, dict) or not isinstance(mlir_pin, dict):
        fail("Request source, symbol, or MLIR pin is missing.")
    receipt_links = (
        ("sourceSha256", source_pin.get("sha256"), "source SHA"),
        ("selectedSymbolSha256", symbol_pin.get("sha256"), "selected symbol SHA"),
        ("mlirSha256", mlir_pin.get("sha256"), "MLIR SHA"),
        ("mlirBytes", mlir_pin.get("bytes"), "MLIR byte length"),
    )
    for receipt_key, request_value, label in receipt_links:
        if receipt.get(receipt_key) != request_value:
            fail(f"ToolBridge receipt {label} does not match request.json.")
    run_links = (
        ("sourceSha256", source_pin.get("sha256"), "source SHA"),
        ("symbolSha256", symbol_pin.get("sha256"), "symbol SHA"),
        ("selectedSymbolSha256", symbol_pin.get("sha256"), "selected symbol SHA"),
        ("mlirSha256", mlir_pin.get("sha256"), "MLIR SHA"),
        ("mlirBytes", mlir_pin.get("bytes"), "MLIR byte length"),
    )
    for run_key, request_value, label in run_links:
        if run_key in run and run.get(run_key) != request_value:
            fail(f"run.json {label} does not match request.json.")
    if "validatorDigest" in request and run.get("validatorDigest") != request.get("validatorDigest"):
        fail("Validator digest differs between request and run.json.")
    if "validatorDigest" in receipt and receipt.get("validatorDigest") != request.get("validatorDigest"):
        fail("Validator digest differs between request and ToolBridge receipt.")

    compiler_assemblies = ("producer", "fixture", "toolBridge", "runner", "validator")
    compiler_files = {f"{name}.dll" for name in compiler_assemblies}
    if compiler_files.intersection(verified):
        for field in compiler_assemblies:
            file_name = f"{field}.dll"
            if file_name not in verified:
                fail(f"Compiler assembly bundle is incomplete, missing {file_name}.")
            pin_matches(verified[file_name], request.get(field), f"request.{field}")

    profile_sha = require_sha(request.get("profileSha"), "request.profileSha")
    simulator_sha = require_sha(request.get("simulatorSha"), "request.simulatorSha")
    if profile_sha != inventory["emitter.json"].get("sha256") or profile_sha != receipt.get("profileSha256"):
        fail("Emitter profile SHA differs across request, inventory, and receipt.")
    if simulator_sha != inventory["simulator.json"].get("sha256"):
        fail("Simulator profile SHA differs between request and inventory.")

    tools = simulator.get("tools")
    if not isinstance(tools, dict):
        fail("simulator.json has no compiler tools object.")
    compiler_pairs = (("icarusSha256", "iverilogSha256"), ("vvpSha256", "vvpSha256"))
    for run_key, profile_key in compiler_pairs:
        run_compiler_sha = require_sha(run.get(run_key), f"run.{run_key}")
        profile_compiler_sha = require_sha(tools.get(profile_key), f"simulator.tools.{profile_key}")
        if run_compiler_sha != profile_compiler_sha:
            fail(f"Compiler digest mismatch between run.json and simulator.json for {run_key}.")
    for tool_name, profile_key in (("iverilog", "iverilogSha256"), ("vvp", "vvpSha256")):
        bundled = [name for name in verified if PurePosixPath(name).name == tool_name]
        if bundled:
            if len(bundled) != 1 or sha256(verified[bundled[0]]) != tools[profile_key]:
                fail(f"Bundled compiler file bytes do not match simulator profile for {tool_name}.")

    emitter_toolchain = emitter.get("toolchain")
    if not isinstance(emitter_toolchain, dict):
        fail("emitter.json has no toolchain object.")
    emitter_sha = require_sha(emitter_toolchain.get("executableSha256"), "emitter.toolchain.executableSha256")
    archive_sha = require_sha(emitter_toolchain.get("packageArchiveSha256"), "emitter.toolchain.packageArchiveSha256")
    if receipt.get("emitterSha256") != emitter_sha or receipt.get("toolchainPackageArchiveSha256") != archive_sha:
        fail("Emitter executable or toolchain archive digest differs from its receipt.")
    if receipt.get("profileStatus") != emitter.get("status") or receipt.get("exitCode") != 0:
        fail("Emitter receipt status or exit code differs from its profile.")
    require_sha(receipt.get("stdoutSha256"), "receipt.stdoutSha256")
    require_sha(receipt.get("stderrSha256"), "receipt.stderrSha256")

    expected_run_names = {"positive"} | {
        name for name in ("mutant", "swap") if f"{name}.sv" in verified
    }
    run_records = run.get("runs")
    if not isinstance(run_records, list) or not run_records:
        fail("run.json has no simulation records.")
    records: dict[str, dict[str, Any]] = {}
    for record in run_records:
        if not isinstance(record, dict) or not isinstance(record.get("name"), str):
            fail("Malformed simulation record in run.json.")
        name = record["name"]
        if name in records:
            fail(f"Duplicate simulation record {name!r}.")
        records[name] = record
    if "positive" not in records:
        fail("Missing positive simulation record.")
    mutations = run.get("mutations")
    if not isinstance(mutations, list) or not mutations:
        fail("run.json must list its RTL mutations.")
    if len(records) != len(mutations) + 1:
        fail("Simulation record count does not equal positive plus declared mutations.")

    for name, record in records.items():
        dut_file = "candidate.sv" if name == "positive" else f"{name}.sv"
        stdout_file = f"{name}.stdout"
        stderr_file = f"{name}.stderr"
        if dut_file not in verified or stdout_file not in verified or stderr_file not in verified:
            fail(f"Simulation {name!r} references a missing DUT or output file.")
        pin_matches(verified[dut_file], record.get("dut"), f"runs.{name}.dut")
        pin_matches(verified[stdout_file], record.get("stdout"), f"runs.{name}.stdout")
        pin_matches(verified[stderr_file], record.get("stderr"), f"runs.{name}.stderr")
        if record.get("compileExit") != 0:
            fail(f"Compiler failed for simulation {name!r}.")
        expected_simulation_exit = 0 if name == "positive" else 1
        if record.get("simulationExit") != expected_simulation_exit:
            fail(f"Unexpected simulation exit status for {name!r}.")
        if record.get("cgroupCleanup") != "PopulatedZeroAndRemoved" or record.get("isolation") != "cgroup-v2+bubblewrap":
            fail(f"Isolation or cleanup evidence differs for simulation {name!r}.")

    if expected_run_names != set(records):
        fail(f"Run records do not match available DUT files. Expected {sorted(expected_run_names)}, found {sorted(records)}.")

    receipt_output = receipt.get("outputFile")
    if not isinstance(receipt_output, str) or receipt_output not in verified:
        fail("ToolBridge receipt output file is not present in the inventory.")
    output_bytes = verified[receipt_output]
    if receipt.get("outputBytes") != len(output_bytes) or receipt.get("outputSha256") != sha256(output_bytes):
        fail("ToolBridge receipt output byte length or digest mismatch.")
    positive = records["positive"]
    if positive["dut"].get("sha256") != receipt.get("outputSha256"):
        fail("Positive simulation DUT does not match the ToolBridge receipt output.")

    return run


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("run_directory", type=Path, help="directory containing run.json and inventory files")
    parser.add_argument("run_json_sha256", help="expected SHA-256 of run.json, supplied independently")
    args = parser.parse_args()
    try:
        expected_sha = require_sha(args.run_json_sha256.lower(), "external run.json SHA-256")
        root = args.run_directory.resolve(strict=True)
        if not root.is_dir():
            fail("Run directory argument is not a directory.")
        run = verify_inventory(root, expected_sha)
    except (InventoryError, OSError) as exc:
        print(f"FAIL {exc}", file=sys.stderr)
        return 1
    print(f"PASS run={run['id']} top={run['top']} mode={run['requestedMode']}/{run['effectiveMode']} inventory=verified")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
