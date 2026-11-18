#!/usr/bin/env python3
"""Independent truth-table and provenance check for selected-layout Store RTL."""
from __future__ import annotations

import argparse
import hashlib
import itertools
import json
from pathlib import Path
import subprocess
import tempfile
import os

ACTIVE_HEAD = "1bfe41a49cf11c80fa6c6aee87accb54b78b331f"
GOLDEN = "6946ccab9d888f7dae0a4d8e18480f436138acd9"
SOURCE_PINS = {
    "source-active-memory.cs": "4b62e108e296c6a6733daa0292079e2ca18581a816888f80562c63ec65d0b1db",
    "source-active-layout.cs": "85b7962ab2b94b01a6562b2cb64c0d826acbe3b3caf0c918d955f78081a96298",
    "source-active-retire.cs": "cfdb51be0e465e485ce1c314dcc957e88cd537e3bd5c5fc374eb4a46eda8d184",
}
MAX_U64 = (1 << 64) - 1


def sha(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def read_json(path: Path):
    return json.loads(path.read_text(encoding="utf-8"))


def layout_valid(segments: list[dict], size: int) -> bool:
    if size not in (1, 2, 4, 8) or not 1 <= len(segments) <= 8:
        return False
    cursor = 0
    for segment in segments:
        offset = segment["offset"]
        physical = segment["physical"]
        length = segment["length"]
        if (length == 0 or offset != cursor or length > size - cursor
                or physical > MAX_U64 - (length - 1)):
            return False
        cursor += length
    return cursor == size


def expected(row: dict) -> dict:
    captured = row["capturedSegments"]
    current = row["currentSegments"]
    size = row["accessSize"]
    valid = layout_valid(captured, size) and layout_valid(current, size)
    same = (valid and row["capturedGeneration"] == row["currentGeneration"]
            and captured == current)
    authorized = all(row["authorized"][:len(captured)])
    translated = row["translationSucceeded"]
    bank_check = row["bankCheck"]
    return {
        # The source guard throws on translation failure before it reads current.Layout.
        # Invalid layout facts are actionable only after successful translation.
        "layoutFactsInvalid": translated and not valid,
        "translationFault": not translated,
        "remapped": translated and valid and not same,
        "domainFault": translated and valid and same and bank_check and not authorized,
        "allowed": translated and valid and same and (not bank_check or authorized),
    }


def render_testbench(vectors: list[dict]) -> bytes:
    lines = [
        "module tb;",
        "reg translation_succeeded,bank_domain_check_enabled;reg [63:0] captured_generation_u64,current_generation_u64,store_access_size_u64,captured_segment_count_u64,current_segment_count_u64;",
    ]
    for side in ("captured", "current"):
        for i in range(8):
            lines.append(f"reg [63:0] {side}_segment_{i}_logical_offset_u64,{side}_segment_{i}_physical_address_u64;reg [15:0] {side}_segment_{i}_length_u16;")
    for i in range(8):
        lines.append(f"reg captured_segment_{i}_range_domain_authorized;")
    lines.extend([
        "wire layout_facts_invalid,translation_fault,layout_remapped,domain_fault,revalidation_allowed;selected_store_revalidation dut(.*);integer checked;initial begin checked=0;"
    ])
    def bit(value: bool) -> str:
        return "1" if value else "0"
    for row in vectors:
        want = expected(row)
        lines.append("// " + row["name"])
        lines.append(f"translation_succeeded=1'b{bit(row['translationSucceeded'])};bank_domain_check_enabled=1'b{bit(row['bankCheck'])};")
        lines.append(f"captured_generation_u64=64'd{row['capturedGeneration']};current_generation_u64=64'd{row['currentGeneration']};store_access_size_u64=64'd{row['accessSize']};captured_segment_count_u64=64'd{len(row['capturedSegments'])};current_segment_count_u64=64'd{len(row['currentSegments'])};")
        for i in range(8):
            c = row["capturedSegments"][i] if i < len(row["capturedSegments"]) else {"offset": 0, "physical": 0, "length": 0}
            n = row["currentSegments"][i] if i < len(row["currentSegments"]) else {"offset": 0, "physical": 0, "length": 0}
            lines.append(f"captured_segment_{i}_logical_offset_u64=64'd{c['offset']};captured_segment_{i}_physical_address_u64=64'd{c['physical']};captured_segment_{i}_length_u16=16'd{c['length']};")
            lines.append(f"current_segment_{i}_logical_offset_u64=64'd{n['offset']};current_segment_{i}_physical_address_u64=64'd{n['physical']};current_segment_{i}_length_u16=16'd{n['length']};")
            auth = i < len(row["authorized"]) and row["authorized"][i]
            lines.append(f"captured_segment_{i}_range_domain_authorized=1'b{bit(auth)};")
        lines.append("#1;")
        lines.append(
            f"if ({{layout_facts_invalid,translation_fault,layout_remapped,domain_fault,revalidation_allowed}} !== "
            f"5'b{bit(want['layoutFactsInvalid'])}{bit(want['translationFault'])}{bit(want['remapped'])}{bit(want['domainFault'])}{bit(want['allowed'])}) "
            f"$fatal(1, \"{row['name']} got=%b%b%b%b%b\",layout_facts_invalid,translation_fault,layout_remapped,domain_fault,revalidation_allowed);"
        )
        lines.append("checked=checked+1;")
    lines.append("$display(\"PASS selected-store revalidation vectors=%0d\",checked);$finish;end endmodule")
    return ("\n".join(lines) + "\n").encode("utf-8")


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--candidate", required=True, type=Path)
    parser.add_argument("--model-project", required=True, type=Path)
    parser.add_argument("--firtool", required=True, type=Path)
    parser.add_argument("--iverilog", required=True, type=Path)
    parser.add_argument("--vvp", required=True, type=Path)
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    candidate = args.candidate.resolve(strict=True)
    model_project = args.model_project.resolve(strict=True)
    output = args.output.resolve()
    if output.exists():
        raise SystemExit(f"output must be new: {output}")

    model_repo = model_project.parent if model_project.name.lower() == "hybridcpu_ise" else model_project
    head = subprocess.check_output(["git", "-C", str(model_repo), "rev-parse", "HEAD"], text=True).strip()
    if head != ACTIVE_HEAD:
        raise SystemExit(f"model HEAD mismatch: {head}")

    artifact_names = [
        "selected-store-revalidation.hwir.json", "selected-store-revalidation.mlir",
        "selected-store-revalidation.sv", "selected-store-revalidation.vectors.json",
        "selected-store-revalidation.tb.sv", "candidate-provenance.json", "simulation.log",
    ] + list(SOURCE_PINS)
    hashes = {name: sha((candidate / name).read_bytes()) for name in artifact_names}
    captured_sources = {}
    current_sources = {}
    for name, pin in SOURCE_PINS.items():
        capture = (candidate / name).read_bytes()
        relative = name.removeprefix("source-active-").replace("-", "/")
        source_map = {
            "source-active-memory.cs": "CloseToHSL/Core/Pipeline/Stages/Memory/CPU_Core.PipelineExecution.Memory.cs",
            "source-active-layout.cs": "CloseToHSL/Core/Runtime/Memory/Translation/CpuPhysicalRangeLayout.cs",
            "source-active-retire.cs": "CloseToHSL/Core/Pipeline/Retire/Evidence/CPU_Core.PipelineExecution.Retire.cs",
        }
        current = (model_project / source_map[name]).read_bytes()
        if sha(capture) != pin or capture != current:
            raise SystemExit(f"captured/current source mismatch for {name}")
        captured_sources[name] = sha(capture)
        current_sources[name] = sha(current)

    provenance = read_json(candidate / "candidate-provenance.json")
    if provenance["schema"] != "circuitweave.selected-store-revalidation-candidate/v1" or \
            provenance["status"] != "SOURCE_BOUND_COMBINATIONAL_REVALIDATION_CANDIDATE" or \
            provenance["modelHead"] != ACTIVE_HEAD or provenance["goldenCommit"] != GOLDEN or \
            provenance["negativeSourceHashDriftRejected"] is not True:
        raise SystemExit("candidate identity or negative-source probe receipt mismatch")
    for item, key in zip(provenance["sources"], SOURCE_PINS, strict=True):
        if item["sha256"] != SOURCE_PINS[key]:
            raise SystemExit("provenance source hash mismatch")
    if provenance["hwir"]["sha256"] != hashes["selected-store-revalidation.hwir.json"] or \
            provenance["mlir"]["sha256"] != hashes["selected-store-revalidation.mlir"] or \
            provenance["vectorSet"]["sha256"] != hashes["selected-store-revalidation.vectors.json"] or \
            provenance["testbench"]["sha256"] != hashes["selected-store-revalidation.tb.sv"] or \
            provenance["vectorSet"]["count"] != len(read_json(candidate / "selected-store-revalidation.vectors.json")):
        raise SystemExit("candidate provenance artifact hashes/count do not match files")

    vectors = read_json(candidate / "selected-store-revalidation.vectors.json")
    if len(vectors) < 20:
        raise SystemExit("truth table too small to cover the required boundaries")
    names = {row["name"] for row in vectors}
    required = {
        "translation-failed", "translation-failed-with-no-layout", "generation-remap", "physical-remap", "ordered-remap",
        "count-remap", "domain-revoked", "later-segment-domain-revoked",
        "max-address-valid", "overflow-captured", "overflow-current", "zero-length",
        "offset-gap", "incomplete-coverage", "overrun", "empty-layout",
        "count-over-eight", "unsupported-size", "current-offset-gap", "current-incomplete",
    }
    required.update(f"valid-count-{count}" for count in range(1, 9))
    required.update(f"valid-size-{size}" for size in (1, 2, 4, 8))
    required.update({"same-authorized", "same-domain-disabled", "translation-failed", "empty-layout", "zero-size", "unsupported-size"})
    required.update(f"slot-{slot}-authorization-denied" for slot in range(8))
    required.update(f"slot-{slot}-{field}-mutant" for slot in range(8) for field in ("offset", "address", "length"))
    required.update(f"{side}-{case}" for side in ("captured", "current") for case in
                    ("zero-length", "non-contiguous", "incomplete-coverage", "over-coverage", "physical-overflow"))
    required.update(f"random-{trial:02d}-{case}" for trial in range(32) for case in ("valid", "remap"))
    if not required <= names:
        raise SystemExit(f"required directed cases absent: {sorted(required - names)}")
    if len(vectors) != 141:
        raise SystemExit(f"expected deterministic 141-vector suite, got {len(vectors)}")
    for row in vectors:
        want = expected(row)
        if row["expected"] != want:
            raise SystemExit(f"independent truth mismatch for {row['name']}: {row['expected']} != {want}")
        if sum(bool(value) for value in want.values()) != 1:
            raise SystemExit(f"outcome flags are not one-hot for {row['name']}")

    tb_bytes = (candidate / "selected-store-revalidation.tb.sv").read_bytes()
    if tb_bytes.decode("utf-8").replace("\r\n", "\n").encode("utf-8") != render_testbench(vectors):
        raise SystemExit("RTL testbench does not exactly encode the independent vectors and outcomes")
    rtl_path = candidate / "selected-store-revalidation.sv"
    rtl = rtl_path.read_text(encoding="utf-8", errors="strict")
    for signal in ("layout_facts_invalid", "translation_fault", "layout_remapped", "domain_fault", "revalidation_allowed"):
        if signal not in rtl:
            raise SystemExit(f"RTL missing output {signal}")
    firtool_result = subprocess.run(
        [str(args.firtool), str(candidate / "selected-store-revalidation.mlir"), "--lower-comb", "--export-verilog", "-o", "NUL"],
        check=False, stdout=subprocess.PIPE, stderr=subprocess.PIPE,
    )
    if firtool_result.returncode or firtool_result.stdout.decode("utf-8").splitlines() != rtl.splitlines():
        raise SystemExit("independent firtool lowering failed or RTL differs from MLIR output")
    with tempfile.TemporaryDirectory(prefix="cw-selected-store-reverify-") as temp_dir:
        executable = Path(temp_dir) / "selected-store-revalidation.vvp"
        env = os.environ.copy()
        suite_bin = args.iverilog.resolve(strict=True).parent
        env["PATH"] = os.pathsep.join([str(suite_bin), str(suite_bin.parent / "lib"), env.get("PATH", "")])
        compile_result = subprocess.run(
            [str(args.iverilog), "-g2012", "-s", "tb", "-o", str(executable), str(rtl_path), str(candidate / "selected-store-revalidation.tb.sv")],
            check=False, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, env=env,
        )
        if compile_result.returncode:
            raise SystemExit(f"independent Icarus compile failed ({compile_result.returncode}): " + compile_result.stdout + compile_result.stderr)
        simulation_result = subprocess.run([str(args.vvp), str(executable)], check=False,
                                           stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, env=env)
        if simulation_result.returncode or not simulation_result.stdout.splitlines() or \
                simulation_result.stdout.splitlines()[0].strip() != f"PASS selected-store revalidation vectors={len(vectors)}":
            raise SystemExit("independent Icarus simulation failed: " + simulation_result.stdout + simulation_result.stderr)

        # A deliberately inverted allow output must be caught by the same independent testbench.
        import re
        mutant_match = re.search(r"(?m)^(\s*assign revalidation_allowed = )(.*?);", rtl)
        if mutant_match is None:
            raise SystemExit("could not locate allow output for RTL mutant")
        mutant_text = (rtl[:mutant_match.start()] + mutant_match.group(1) + "~(" + mutant_match.group(2) + ");" + rtl[mutant_match.end():])
        mutant_path = candidate / "selected-store-revalidation.mutant.sv"
        if mutant_path.exists():
            if mutant_path.read_text(encoding="utf-8") != mutant_text:
                raise SystemExit("existing RTL mutant differs from expected inverted-allow mutant")
        else:
            mutant_path.write_text(mutant_text, encoding="utf-8", newline="\n")
        mutant_exe = Path(temp_dir) / "selected-store-revalidation-mutant.vvp"
        mutant_compile = subprocess.run(
            [str(args.iverilog), "-g2012", "-s", "tb", "-o", str(mutant_exe), str(mutant_path), str(candidate / "selected-store-revalidation.tb.sv")],
            check=False, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, env=env,
        )
        if mutant_compile.returncode:
            raise SystemExit("mutant Icarus compile failed: " + mutant_compile.stdout + mutant_compile.stderr)
        mutant_run = subprocess.run([str(args.vvp), str(mutant_exe)], check=False,
                                    stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, env=env)
        if mutant_run.returncode == 0 or "same-authorized" not in mutant_run.stdout + mutant_run.stderr:
            raise SystemExit("independent testbench did not catch inverted-allow RTL mutant")
        hashes["selected-store-revalidation.mutant.sv"] = sha(mutant_path.read_bytes())

    output.parent.mkdir(parents=True, exist_ok=True)
    receipt = {
        "schema": "circuitweave.selected-store-revalidation-independent-check/v1",
        "status": "PASS_SOURCE_BYTES_INDEPENDENT_TRUTH_TABLE_AND_ICARUS_RTL",
        "modelHead": head,
        "goldenCommit": GOLDEN,
        "sourceHashes": captured_sources,
        "currentSourceHashes": current_sources,
        "artifactHashes": hashes,
        "vectorCount": len(vectors),
        "scenarioNames": sorted(names),
        "expectedOutcomes": {
            "translationFault": sum(row["expected"]["translationFault"] for row in vectors),
            "layoutFactsInvalid": sum(row["expected"]["layoutFactsInvalid"] for row in vectors),
            "remapped": sum(row["expected"]["remapped"] for row in vectors),
            "domainFault": sum(row["expected"]["domainFault"] for row in vectors),
            "allowed": sum(row["expected"]["allowed"] for row in vectors),
        },
        "negativeSourceHashDriftRejected": True,
        "independentFirtoolLowering": "PASS; regenerated RTL bytes match candidate",
        "independentIcarus": "PASS; firtool RTL and testbench recompiled/re-simulated",
        "rtlMutant": "PASS; inverted revalidation_allowed was rejected by same testbench",
        "toolPaths": {"firtool": str(args.firtool.resolve()), "iverilog": str(args.iverilog.resolve()), "vvp": str(args.vvp.resolve())},
        "toolVersions": {
            "firtool": subprocess.check_output([str(args.firtool), "--version"], text=True, stderr=subprocess.STDOUT).splitlines()[-1],
            "iverilog": subprocess.check_output([str(args.iverilog), "-V"], text=True, stderr=subprocess.STDOUT, env=env).splitlines()[0],
            "vvp": subprocess.check_output([str(args.vvp), "-V"], text=True, stderr=subprocess.STDOUT, env=env).splitlines()[0],
        },
        "scope": "Active-only combinational source projection; Icarus checks RTL truth table. No runtime Store publication, ticket transition, physical RAM contract, or Golden parity.",
    }
    output.write_text(json.dumps(receipt, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"status": receipt["status"], "vectorCount": len(vectors), "output": str(output)}))


if __name__ == "__main__":
    main()
