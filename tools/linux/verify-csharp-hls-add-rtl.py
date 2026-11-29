#!/usr/bin/env python3
"""Independently simulate one manifest-bound unsigned HWIR add candidate with Icarus Verilog."""

import argparse
import hashlib
import json
from pathlib import Path, PurePosixPath
import re
import stat
import shutil
import subprocess
import sys
import tempfile

MAX_MANIFEST_BYTES = 1024 * 1024
MAX_INDEX_BYTES = 4 * 1024 * 1024
MAX_HWIR_BYTES = 4 * 1024 * 1024
MAX_RTL_BYTES = 16 * 1024 * 1024


def sha(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def unique_object(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError(f"duplicate JSON property: {key}")
        result[key] = value
    return result


def read_json(path: Path, maximum: int):
    info = path.lstat()
    if not stat.S_ISREG(info.st_mode) or info.st_size < 1 or info.st_size > maximum:
        raise ValueError(f"JSON file is not regular or exceeds its {maximum}-byte bound: {path.name}")
    data = path.read_bytes()
    if len(data) != info.st_size:
        raise ValueError(f"JSON file is empty or exceeds its {maximum}-byte bound: {path.name}")
    return json.loads(data, object_pairs_hook=unique_object), data


def artifact_path(root: Path, relative: str) -> Path:
    if not isinstance(relative, str) or "\\" in relative:
        raise ValueError("manifest artifact path is malformed")
    item = PurePosixPath(relative)
    if item.is_absolute() or not item.parts or any(part in ("", ".", "..") for part in item.parts):
        raise ValueError("manifest artifact path is unsafe")
    path = root.joinpath(*item.parts)
    resolved = path.resolve(strict=True)
    root_resolved = root.resolve(strict=True)
    if root_resolved not in resolved.parents:
        raise ValueError("manifest artifact escapes publication root")
    current = root_resolved
    for part in path.relative_to(root).parts:
        current /= part
        if current.is_symlink():
            raise ValueError("manifest artifact path contains a symbolic link")
    if not stat.S_ISREG(path.stat().st_mode):
        raise ValueError("manifest artifact is not a regular file")
    return path


def pinned_artifact(root: Path, artifacts: dict, artifact_id: str, kind: str, maximum: int):
    row = artifacts.get(artifact_id)
    if not isinstance(row, dict) or row.get("kind") != kind:
        raise ValueError(f"manifest does not bind required {kind} artifact {artifact_id!r}")
    path = artifact_path(root, row.get("relativePath"))
    info = path.stat()
    declared_bytes = row.get("byteLength")
    if (not isinstance(declared_bytes, int) or isinstance(declared_bytes, bool) or
            declared_bytes < 0 or declared_bytes > maximum or info.st_size != declared_bytes):
        raise ValueError(f"manifest artifact length is outside its bound: {artifact_id}")
    data = path.read_bytes()
    if (len(data) != declared_bytes or
            not isinstance(row.get("sha256"), str) or sha(data) != row["sha256"].lower()):
        raise ValueError(f"manifest-bound artifact SHA or length mismatch: {artifact_id}")
    return path, data, row["sha256"].lower()


def get_add_width(hwir: dict, root_id: str):
    if (hwir.get("domain") != "CircuitWeave/HWIR/canonical/v1" or
            hwir.get("schemaVersion") != "hwir/v0.1" or hwir.get("topModule") is None or
            not isinstance(hwir.get("modules"), list) or len(hwir["modules"]) != 1):
        raise ValueError("HWIR is outside the single-module combinational add verifier profile")
    module = hwir["modules"][0]
    top = hwir["topModule"]
    if (not isinstance(top, str) or not re.fullmatch(r"[A-Za-z_][A-Za-z0-9_$]*", top) or
            module.get("id") != top or module.get("instances") not in ([], None)):
        raise ValueError("HWIR hierarchy is outside the single-module verifier profile")
    ports = module.get("ports")
    if not isinstance(ports, list) or len(ports) != 3:
        raise ValueError("HWIR must have exactly two inputs and one output")
    port_map = {port.get("name"): port for port in ports if isinstance(port, dict)}
    if set(port_map) != {"a", "b", "result"}:
        raise ValueError("HWIR add port names must be a, b and result")
    widths = set()
    for name, direction in (("a", "Input"), ("b", "Input"), ("result", "Output")):
        port = port_map[name]
        typ = port.get("type")
        if (port.get("direction") != direction or port.get("kind") != "Data" or not isinstance(typ, dict) or
                typ.get("width") not in (32, 64) or typ.get("signedness") != "Unsigned" or
                typ.get("fourState") is not False):
            raise ValueError("HWIR ports must use matching two-state unsigned 32-bit or 64-bit values")
        widths.add(typ["width"])
    if len(widths) != 1:
        raise ValueError("HWIR add port widths differ")
    width = widths.pop()
    contract = module.get("contract") or {}
    semantic_id = contract.get("semanticId")
    if (not isinstance(semantic_id, str) or not semantic_id or len(semantic_id) > 256 or
            contract.get("kind") != "Combinational" or
            contract.get("overflow") != "Wrap" or contract.get("faults") != "None" or
            contract.get("ports") != ports or
            (contract.get("timing") or {}).get("latencyCycles") != 0 or
            (contract.get("timing") or {}).get("initiationInterval") != 1 or
            contract.get("reset") is not None or contract.get("memory") is not None):
        raise ValueError("HWIR contract is not the selected total combinational wrap-add root")
    nodes = module.get("nodes")
    if not isinstance(nodes, list) or len(nodes) not in (2, 5):
        raise ValueError("HWIR is outside the direct-add and bounded conditional-add profiles")
    if any(not isinstance(node, dict) for node in nodes):
        raise ValueError("HWIR node inventory is malformed")
    node_by_id = {node.get("id"): node for node in nodes}
    if len(node_by_id) != len(nodes) or None in node_by_id:
        raise ValueError("HWIR node identities are malformed or duplicated")
    drivers = [node for node in nodes if node.get("kind") == "drive"]
    operations = [node for node in nodes if node.get("kind") == "op"]
    if len(drivers) != 1 or drivers[0].get("outputPort") != "result":
        raise ValueError("HWIR must contain one result output driver")
    add_type = {"width": width, "signedness": "Unsigned", "fourState": False}
    adds = [node for node in operations if node.get("opcode") == "add"]
    if (len(adds) != 1 or adds[0].get("operands") != ["a", "b"] or
            adds[0].get("resultType") != add_type or adds[0].get("overflow") != "Wrap" or
            adds[0].get("faults") != "None"):
        raise ValueError("HWIR must contain one exact unsigned wrap-add from a,b")
    if len(nodes) == 2:
        if len(operations) != 1 or drivers[0].get("value") != adds[0].get("id"):
            raise ValueError("direct-add HWIR must drive the output from its add result")
        semantics = "direct-add"
    else:
        by_opcode = {node.get("opcode"): node for node in operations}
        predicate_type = {"width": 1, "signedness": "Unsigned", "fourState": False}
        if (len(operations) != 4 or set(by_opcode) != {"lt_unsigned", "not", "add", "mux"} or
                by_opcode["lt_unsigned"].get("operands") != ["b", "a"] or
                by_opcode["lt_unsigned"].get("resultType") != predicate_type or
                by_opcode["not"].get("operands") != [by_opcode["lt_unsigned"].get("id")] or
                by_opcode["not"].get("resultType") != predicate_type or
                by_opcode["mux"].get("operands") != [by_opcode["not"].get("id"), adds[0].get("id"), "a"] or
                by_opcode["mux"].get("resultType") != add_type or
                drivers[0].get("value") != by_opcode["mux"].get("id")):
            raise ValueError("conditional HWIR must be exactly (a <= b) ? wrap_add(a,b) : a")
        semantics = "add-when-a-le-b-else-a"
    if any(node.get("overflow") != "Wrap" or node.get("faults") != "None" for node in operations):
        raise ValueError("HWIR operations must explicitly use wrap overflow and no faults")
    if not isinstance(hwir.get("toolchain"), dict):
        raise ValueError("HWIR toolchain identity is missing")
    return width, top, semantics, semantic_id


def testbench(top: str, width: int, vectors):
    lines = ["module cw_hls_independent_tb;", f"reg [{width - 1}:0] a, b;",
             f"wire [{width - 1}:0] result;", f"{top} dut(.a(a), .b(b), .result(result));", "initial begin"]
    digits = width // 4
    for index, (left, right, expected) in enumerate(vectors):
        lines.extend((f"  a = {width}'h{left:0{digits}x}; b = {width}'h{right:0{digits}x}; #1;",
                      f"  if (result !== {width}'h{expected:0{digits}x}) $fatal(1, \"vector {index} mismatch\");"))
    lines.extend((f'  $display("PASS independent Icarus unsigned add vectors=%0d width=%0d", {len(vectors)}, {width});',
                  "  $finish;", "end", "endmodule", ""))
    return "\n".join(lines)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--publication", type=Path, required=True)
    parser.add_argument("--root-id", required=True)
    parser.add_argument("--seed", type=int, default=20261129)
    parser.add_argument("--random-vectors", type=int, default=128)
    parser.add_argument("--iverilog-sha256", required=True)
    parser.add_argument("--vvp-sha256", required=True)
    args = parser.parse_args()
    try:
        if (not args.publication.is_dir() or args.publication.is_symlink() or
                args.random_vectors not in range(1, 4097)):
            raise ValueError("publication directory or random vector bound is invalid")
        manifest_path = args.publication / "studio.project.json"
        manifest, manifest_bytes = read_json(manifest_path, MAX_MANIFEST_BYTES)
        if manifest.get("schemaVersion") != "cwstudio.project/v1":
            raise ValueError("unsupported Studio publication manifest")
        rows = manifest.get("artifacts")
        if not isinstance(rows, list):
            raise ValueError("manifest artifact inventory is missing")
        artifacts = {}
        for row in rows:
            if not isinstance(row, dict) or not isinstance(row.get("id"), str) or row["id"] in artifacts:
                raise ValueError("manifest artifact IDs are malformed or duplicated")
            artifacts[row["id"]] = row
        _, index_bytes, index_sha = pinned_artifact(args.publication, artifacts,
            "csharp-hls-design-index", "candidateRunProvenance", MAX_INDEX_BYTES)
        index = json.loads(index_bytes, object_pairs_hook=unique_object)
        if index.get("schema") not in ("circuitweave.csharp-hls-design-index/v1",
                                       "circuitweave.csharp-hls-design-index/v3"):
            raise ValueError("unsupported C# HLS design index")
        matches = [root for root in index.get("roots", []) if isinstance(root, dict) and root.get("rootId") == args.root_id]
        if len(matches) != 1:
            raise ValueError("selected root is missing or duplicated in design index")
        root = matches[0]
        if (root.get("status") != "CandidateHwirPublished" or root.get("rtlStatus") != "CandidateOnly" or
                root.get("rtlArtifactId") is None or root.get("rtlArtifactSha256") is None or
                root.get("designArtifactId") is None or root.get("canonicalHwirSha256") is None):
            raise ValueError("selected root does not bind both candidate HWIR and emitted RTL")
        hwir_path, hwir_bytes, hwir_sha = pinned_artifact(args.publication, artifacts,
            root["designArtifactId"], "hardwareIr", MAX_HWIR_BYTES)
        rtl_path, rtl_bytes, rtl_sha = pinned_artifact(args.publication, artifacts,
            root["rtlArtifactId"], "systemVerilog", MAX_RTL_BYTES)
        if (hwir_sha != root["canonicalHwirSha256"].lower() or
                hwir_sha != root["designArtifactSha256"].lower() or
                rtl_sha != root["rtlArtifactSha256"].lower()):
            raise ValueError("design index and manifest artifact pins disagree")
        hwir = json.loads(hwir_bytes, object_pairs_hook=unique_object)
        width, top, semantics, semantic_id = get_add_width(hwir, args.root_id)
        mask = (1 << width) - 1
        vectors = [(0, 0), (0, mask), (mask, 0), (mask, 1), (mask, mask),
                   (mask // 2, mask // 2 + 1), (mask // 2 + 1, mask // 2)]
        bytes_per_value = width // 8
        for vector_index in range(args.random_vectors):
            vector_seed = hashlib.sha256((f"circuitweave-csharp-hls-add-vectors/v1\n{args.seed}\n" +
                                          f"{width}\n{vector_index}").encode("ascii")).digest()
            vectors.append((int.from_bytes(vector_seed[:bytes_per_value], "big"),
                            int.from_bytes(vector_seed[bytes_per_value:2 * bytes_per_value], "big")))
        expected = [(left, right,
                     (left + right) & mask if semantics == "direct-add" or left <= right else left)
                    for left, right in vectors]
        vector_digits = width // 4
        vector_set_sha = sha("".join(f"{left:0{vector_digits}x},{right:0{vector_digits}x},{value:0{vector_digits}x}\n"
                                     for left, right, value in expected).encode("ascii"))
        iverilog = shutil.which("iverilog")
        vvp = shutil.which("vvp")
        if not iverilog or not vvp:
            raise ValueError("independent simulator unavailable: iverilog and vvp must be on PATH")
        iverilog_path = Path(iverilog).resolve(strict=True)
        vvp_path = Path(vvp).resolve(strict=True)
        if (not stat.S_ISREG(iverilog_path.stat().st_mode) or not stat.S_ISREG(vvp_path.stat().st_mode) or
                iverilog_path.stat().st_size > 512 * 1024 * 1024 or vvp_path.stat().st_size > 512 * 1024 * 1024):
            raise ValueError("Icarus compiler and runner must be regular files within the 512 MiB tool bound")
        iverilog_sha = sha(iverilog_path.read_bytes())
        vvp_sha = sha(vvp_path.read_bytes())
        if (not re.fullmatch(r"[0-9a-fA-F]{64}", args.iverilog_sha256) or
                not re.fullmatch(r"[0-9a-fA-F]{64}", args.vvp_sha256) or
                iverilog_sha != args.iverilog_sha256.lower() or vvp_sha != args.vvp_sha256.lower()):
            raise ValueError("Icarus compiler or runner differs from the externally supplied SHA-256 pin")
        version = subprocess.run([iverilog, "-V"], capture_output=True, text=True, timeout=15, check=False)
        version_line = (version.stdout or version.stderr).splitlines()[0].strip()
        if version.returncode != 0 or not version_line.startswith("Icarus Verilog version "):
            raise ValueError("Icarus Verilog version probe failed")
        with tempfile.TemporaryDirectory(prefix="cwhls-rtl-check-") as temporary:
            temporary_path = Path(temporary)
            tb_path = temporary_path / "independent_tb.sv"
            sim_path = temporary_path / "simulation.out"
            tb_path.write_text(testbench(top, width, expected), encoding="utf-8", newline="\n")
            compile_run = subprocess.run([iverilog, "-g2012", "-s", "cw_hls_independent_tb", "-o",
                                          str(sim_path), str(rtl_path), str(tb_path)],
                                         capture_output=True, text=True, timeout=60, check=False)
            if compile_run.returncode != 0:
                raise ValueError("Icarus refused the manifest-bound emitted RTL: " + compile_run.stderr[-2000:])
            simulate = subprocess.run([vvp, str(sim_path)], capture_output=True, text=True, timeout=60, check=False)
            if simulate.returncode != 0 or "PASS independent Icarus" not in simulate.stdout:
                raise ValueError("independent RTL simulation mismatch: " + (simulate.stderr + simulate.stdout)[-2000:])
            rtl_text = rtl_bytes.decode("utf-8")
            mutant_text, mutant_count = re.subn(r"\ba\s*\+\s*b\b", "a ^ b", rtl_text)
            if mutant_count != 1:
                raise ValueError("emitted RTL does not contain one bounded a+b expression for the mutation check")
            mutant_rtl_path = temporary_path / "mutated_candidate.sv"
            mutant_sim_path = temporary_path / "mutated_simulation.out"
            mutant_rtl_path.write_text(mutant_text, encoding="utf-8", newline="\n")
            mutant_compile = subprocess.run([iverilog, "-g2012", "-s", "cw_hls_independent_tb", "-o",
                                             str(mutant_sim_path), str(mutant_rtl_path), str(tb_path)],
                                            capture_output=True, text=True, timeout=60, check=False)
            if mutant_compile.returncode != 0:
                raise ValueError("Icarus refused the coherent arithmetic mutant: " + mutant_compile.stderr[-2000:])
            mutant_expected_index = next((index for index, (left, right, value) in enumerate(expected)
                                           if value != ((left ^ right) & mask if
                                                        semantics == "direct-add" or left <= right else left)), None)
            if mutant_expected_index is None:
                raise ValueError("deterministic vectors do not distinguish add from XOR")
            mutant_simulate = subprocess.run([vvp, str(mutant_sim_path)], capture_output=True, text=True,
                                             timeout=60, check=False)
            mutant_output = mutant_simulate.stderr + mutant_simulate.stdout
            if (mutant_simulate.returncode == 0 or
                    f"vector {mutant_expected_index} mismatch" not in mutant_output):
                raise ValueError("independent RTL check did not reject the XOR mutant at the expected vector: " +
                                 mutant_output[-2000:])
        report = {"schema": "circuitweave.csharp-hls-independent-rtl-check/v1", "status": "PASS",
                  "scope": "independent-RTL-check-for-bounded-unsigned-wrap-add-profile", "rootId": args.root_id,
                  "publicationRoot": str(args.publication.resolve()),
                  "manifestSha256": sha(manifest_bytes), "designIndexSha256": index_sha,
                  "canonicalHwirSha256": hwir_sha, "rtlSha256": rtl_sha,
                  "hwirBytes": len(hwir_bytes), "rtlBytes": len(rtl_bytes),
                  "hwirSemanticId": semantic_id,
                  "topModule": top, "width": width, "semantics": semantics,
                  "vectors": len(expected), "seed": args.seed,
                  "vectorGenerator": "circuitweave-csharp-hls-add-vectors/v1",
                  "vectorSetSha256": vector_set_sha,
                  "simulator": {"id": "iverilog", "path": str(iverilog_path), "version": version_line,
                                "sha256": iverilog_sha},
                  "runner": {"id": "vvp", "path": str(vvp_path), "sha256": vvp_sha},
                  "mutant": f"a + b to a ^ b rejected at vector {mutant_expected_index}",
                  "evidence": "independent RTL simulation; no source equivalence or target qualification"}
        print(json.dumps(report, separators=(",", ":")))
        return 0
    except (OSError, ValueError, TypeError, KeyError, IndexError, json.JSONDecodeError,
            subprocess.TimeoutExpired, UnicodeError) as error:
        print(json.dumps({"schema": "circuitweave.csharp-hls-independent-rtl-check/v1",
                          "status": "REFUSED", "code": "CWHLS5001", "message": str(error)},
                         separators=(",", ":")), file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
