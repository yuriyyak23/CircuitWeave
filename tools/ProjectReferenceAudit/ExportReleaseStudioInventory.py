#!/usr/bin/env python3
"""Export a Release Roslyn replay as a complete, source-only Studio inventory."""
from __future__ import annotations

import argparse
import base64
import hashlib
import json
import os
from pathlib import Path


def sha(raw: bytes) -> str:
    return hashlib.sha256(raw).hexdigest()


def read_json(path: Path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def io_path(path: Path) -> str:
    value = os.path.abspath(os.fspath(path))
    if os.name == "nt" and len(value) >= 248 and not value.startswith("\\\\?\\"):
        return "\\\\?\\" + value
    return value


def read_bytes(path: Path) -> bytes:
    with open(io_path(path), "rb") as stream:
        return stream.read()


def write_json(path: Path, value) -> bytes:
    raw = (json.dumps(value, ensure_ascii=False, separators=(",", ":")) + "\n").encode("utf-8")
    path.write_bytes(raw)
    return raw


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--semantic-report", required=True, type=Path)
    parser.add_argument("--source-capture", required=True, type=Path)
    parser.add_argument("--project-graph", required=True, type=Path)
    parser.add_argument("--generator-manifest", required=True, type=Path)
    parser.add_argument("--generated-root", required=True, type=Path)
    parser.add_argument("--csc-closure", required=True, type=Path)
    parser.add_argument("--independent-check", required=True, type=Path)
    parser.add_argument("--model-head", required=True)
    parser.add_argument("--golden-commit", required=True)
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()

    output = args.output.resolve()
    if output.exists():
        raise SystemExit(f"refusing existing output: {output}")
    report = read_json(args.semantic_report)
    capture = read_json(args.source_capture)
    graph = read_json(args.project_graph)
    generator = read_json(args.generator_manifest)
    closure = read_json(args.csc_closure)
    independent = read_json(args.independent_check)
    if report.get("schema") != "hardwarebridge.semantic-inventory/v1" or report.get("configuration") != "Release":
        raise ValueError("semantic report is not a Release HardwareBridge inventory")
    if capture.get("schema") != "circuitweave.msbuild-source-byte-inventory.v1" or capture.get("properties", {}).get("Configuration") != "Release":
        raise ValueError("source capture is not a Release Csc capture")
    if report.get("sourceInventorySha256") != sha(args.source_capture.read_bytes()):
        raise ValueError("semantic report and source capture identities differ")
    if (graph.get("schema") != "hardwarebridge.msbuild-project-graph/v1" or
            report.get("projectGraphSha256") != sha(args.project_graph.read_bytes()) or
            graph.get("rootInventorySha256") != sha(args.source_capture.read_bytes())):
        raise ValueError("semantic report, project graph and source capture identities differ")
    if generator.get("schema") != "circuitweave.msbuild-generator-output-manifest/v1" or not str(generator.get("status", "")).startswith("PASS"):
        raise ValueError("generator manifest is not a passing evaluated Csc output capture")
    if closure.get("schema") != "circuitweave.msbuild-evaluated-csc-closure/v1":
        raise ValueError("unsupported evaluated Csc closure schema")
    independent_status = str(independent.get("status", independent.get("result", "")))
    if not independent_status.startswith("PASS") or independent.get("rootDiagnostics", 0) != 0 or independent.get("dependencyCompilationDiagnostics", 0) != 0:
        raise ValueError("Release semantic replay independent check did not pass")
    if len(report.get("types", [])) != 3183 or len(capture.get("files", [])) != 1138 or len(capture.get("generatedSources", [])) != 50:
        raise ValueError("unexpected Release type/source/generated-output cardinality")
    if args.golden_commit != "6946ccab9d888f7dae0a4d8e18480f436138acd9":
        raise ValueError("pinned Golden commit mismatch")

    generated_root = args.generated_root.resolve()
    root_project = next((project for project in closure.get("projects", [])
                         if project.get("projectName") == report.get("rootAssembly")), None)
    if root_project is None:
        raise ValueError("root project analyzer inputs missing from Csc closure")
    generator_analyzers = [item for item in root_project.get("inputs", {}).get("Analyzers", [])
                           if item.get("path", "").replace("\\", "/").endswith("/System.Text.Json.SourceGeneration.dll")]
    if len(generator_analyzers) != 1:
        raise ValueError("expected one captured System.Text.Json source generator analyzer")
    generator_assembly = generator_analyzers[0]
    if (sha(read_bytes(Path(generator_assembly["path"]))) != generator_assembly["sha256"] or
            len(read_bytes(Path(generator_assembly["path"]))) != generator_assembly["length"]):
        raise ValueError("captured generator assembly bytes stale")
    manifest_by_path = {x["path"]: x for x in generator["files"]}
    capture_generated = {}
    for item in capture["generatedSources"]:
        normalized = item["path"].replace("\\", "/")
        marker = "/generated/"
        if marker not in normalized:
            raise ValueError("captured generated source path is not rooted under generated/: " + item["path"])
        relative = normalized.rsplit(marker, 1)[1]
        if relative in capture_generated:
            raise ValueError("duplicate captured generated source: " + relative)
        capture_generated[relative] = item
    if len(manifest_by_path) != len(generator["files"]) or set(manifest_by_path) != set(capture_generated):
        raise ValueError("captured generator output sets differ")
    generated_files = []
    generated_index = []
    for relative, item in manifest_by_path.items():
        path = generated_root.joinpath(*Path(relative).parts)
        raw = read_bytes(path)
        captured = capture_generated[relative]
        if (sha(raw) != item["sha256"] or len(raw) != item["bytes"] or
                captured.get("sha256") != item["sha256"] or captured.get("length") != item["bytes"]):
            raise ValueError(f"generated source bytes stale or mismatched: {relative}")
        generated_index.append({"path": relative, "sha256": item["sha256"], "length": len(raw),
                                "generator": item["generator"], "hintName": item["hintName"]})
        generated_files.append({"path": relative, "bytes": base64.b64encode(raw).decode("ascii")})

    root_source_paths = {str(Path(item["path"]).resolve()).casefold() for item in capture["files"]}
    closure_source_items = []
    for project in closure["projects"]:
        for item in project.get("inputs", {}).get("Sources", []):
            closure_source_items.append({**item, "projectName": project["projectName"]})
    source_files = []
    source_bundle_files = []
    source_paths = set()
    for item in closure_source_items:
        path = Path(item["path"])
        key = str(path.resolve()).casefold()
        if key in source_paths:
            raise ValueError(f"duplicate captured source path: {path}")
        source_paths.add(key)
        raw = read_bytes(path)
        expected_length = item.get("length", item.get("bytes"))
        if sha(raw) != item["sha256"] or len(raw) != expected_length:
            raise ValueError(f"captured Release source bytes stale: {path}")
        source_files.append({"path": str(path), "sha256": item["sha256"], "length": expected_length,
                             "status": "captured", "project": item["projectName"]})
        source_bundle_files.append({"path": str(path), "bytes": base64.b64encode(raw).decode("ascii")})
    report_files = {str(Path(x["path"]).resolve()).casefold(): x for x in report["files"]}
    if not set(report_files).issubset(source_paths) or set(report_files) != root_source_paths:
        raise ValueError("semantic root report/capture files are not a subset of the six-project Csc source set")
    for item in capture["files"]:
        other = report_files[str(Path(item["path"]).resolve()).casefold()]
        if (item["sha256"], item["length"]) != (other["sha256"], other["length"]):
            raise ValueError(f"semantic report source identity mismatch: {item['path']}")
    declaration_source_paths = {str(Path(declaration["location"]["file"]).resolve()).casefold()
                                for typ in report["types"] for declaration in typ["declarations"]
                                if (declaration.get("provenance") or {}).get("origin") != "generated-source-text"}
    generated_absolute_paths = {str(generated_root.joinpath(*Path(relative).parts).resolve()).casefold()
                                for relative in manifest_by_path}
    declaration_generated_paths = {str(Path(declaration["location"]["file"]).resolve()).casefold()
                                   for typ in report["types"] for declaration in typ["declarations"]
                                   if (declaration.get("provenance") or {}).get("origin") == "generated-source-text"}
    if not declaration_source_paths.issubset(source_paths) or not declaration_generated_paths.issubset(generated_absolute_paths):
        raise ValueError("one or more Release semantic declarations have no captured source/generated file")

    symbols = []
    for typ in report["types"]:
        symbol = typ["symbol"]
        member_rows = []
        for member in typ["members"]:
            member_rows.append({
                "id": member["id"], "kind": member["kind"], "symbol": member["symbol"],
                "locations": member["locations"], "accessibility": member.get("accessibility"),
                "isStatic": member.get("isStatic", False), "attributes": member.get("attributes", []),
                "observedDependencyCount": len(member.get("dependencies", [])),
            })
        symbols.append({
            "symbol": symbol, "assembly": typ["assembly"], "kind": typ["kind"],
            "namespace": typ["namespace"], "containingType": typ.get("containingType"),
            "metadataName": typ["metadataName"], "accessibility": typ["accessibility"],
            "attributes": typ["attributes"], "dependencies": typ["dependencies"],
            "coverage": {"inventory": "partial-semantic", "hardwareRole": "unclassified",
                         "hwir": "not-established", "rtl": "not-established", "simulation": "not-run",
                         "independentVerification": "not-run", "studio": "not-published"},
            "declarations": [{**{k: d.get(k) for k in ("location", "memberIds", "modifiers", "attributes")},
                              "provenance": {"origin": (d.get("provenance") or {}).get("origin", "captured-source")}}
                             for d in typ["declarations"]],
            "members": member_rows,
            "role": "unclassified",
            "blockingReason": "Release source symbol is inventoried; no qualified hardware role or source-to-HWIR elaboration is established.",
            "stages": {"inventory": "independent-release-replay-unqualified", "hwir": "not-mapped",
                       "rtl": "not-mapped", "simulation": "not-run", "independentVerification": "not-established"},
            "producerStageStatus": {"inventory": "observed-unqualified", "hwir": "not-mapped", "rtl": "not-mapped",
                                    "simulation": "not-run", "independentVerification": "not-established",
                                    "studio": "release-source-inventory-published; interactive-ui-not-verified"},
        })

    semantic_hash = sha(args.semantic_report.read_bytes())
    capture_hash = sha(args.source_capture.read_bytes())
    generator_hash = sha(args.generator_manifest.read_bytes())
    independent_hash = sha(args.independent_check.read_bytes())
    index = {
        "schema": "circuitweave.source-coverage-index/v1", "disposition": "incomplete-unqualified",
        "semanticReportSha256": semantic_hash, "semanticReport": str(args.semantic_report.resolve()),
        "limitations": report["limitations"] + [
            "Inventory is an independent Roslyn reconstruction from captured Release Csc inputs, not target-time compiler semantic equivalence.",
            "All Release symbols remain source-only unless a separate source-map relation applies; no full Processor HWIR or RTL elaboration is established.",
        ],
        "project": report["project"], "configuration": "Release", "targetFramework": report["targetFramework"],
        "defines": report["defines"], "sdk": "11.0.100", "symbols": symbols,
        "projectEvaluation": {"mode": "six-project Release Csc closure plus per-project-reference Roslyn replay",
                              "rootSourceCount": len(capture["files"]), "projectSourceCount": len(source_files),
                              "projectCount": len(closure["projects"]), "generatorOutputCount": len(generated_index),
                              "projectGraphSha256": report["projectGraphSha256"]},
        "capturedSourceFiles": source_files, "generatedSourceFiles": generated_index,
        "generatedSourceProvenance": {"path": generator_assembly["path"], "sha256": generator_assembly["sha256"],
                                       "manifestSha256": generator_hash, "status": "opt-in-unqualified"},
        "captureVerification": {"schema": "circuitweave.source-capture-check/v1", "status": "producer-reported-listed-inputs-match",
                                "semanticReportSha256": semantic_hash, "sourceCaptureSha256": capture_hash,
                                "projectGraphSha256": sha(args.project_graph.read_bytes()),
                                "generatorManifestSha256": generator_hash, "independentReplayCheckSha256": independent_hash,
                                "checkedFiles": len(source_files), "rootSourceFilesChecked": len(capture["files"]),
                                "generatorOutputsChecked": len(generated_index),
                                "scope": "Exporter rehashed the listed Release source and generated bytes against evaluated Csc capture at publication time; the Studio consumer trusts this producer receipt and does not rerun those checks. Semantic replay remains unqualified."},
    }
    index_bytes = (json.dumps(index, ensure_ascii=False, separators=(",", ":")) + "\n").encode("utf-8")
    capture_bundle = {"schema": "circuitweave.captured-sources/v1", "inventorySha256": sha(index_bytes),
                      "files": source_bundle_files, "generatedFiles": generated_files}
    capture_bytes = (json.dumps(capture_bundle, ensure_ascii=False, separators=(",", ":")) + "\n").encode("utf-8")
    strings: list[str] = []
    string_ids: dict[str, int] = {}

    def intern(value: str) -> int:
        if not value or len(value) > 8192:
            raise ValueError("Invalid dependency string")
        if value not in string_ids:
            string_ids[value] = len(strings)
            strings.append(value)
        return string_ids[value]

    dependency_members = []
    edge_count = 0
    for typ in report["types"]:
        for member in typ["members"]:
            edges = []
            for edge in member.get("dependencies", []):
                loc = edge["firstLocation"]
                edges.append([intern(edge["kind"]), intern(edge["target"]), intern(edge["targetDisplay"]),
                              intern(edge["targetAssembly"]), intern(loc["file"]), loc["startLine"],
                              loc["startColumn"], loc["endLine"], loc["endColumn"]])
                edge_count += 1
            if edges:
                dependency_members.append([intern(typ["assembly"]), intern(typ["symbol"]), intern(member["id"]), edges])
    dependency_index = {"schema": "circuitweave.source-dependency-index/v1", "disposition": "incomplete-unqualified",
                        "semanticReportSha256": semantic_hash,
                        "scope": "Observed bound references only; dynamic, implicit and dataflow edges may be missing. Not hardware connectivity.",
                        "strings": strings, "members": dependency_members, "edgeCount": edge_count}
    dependency_bytes = (json.dumps(dependency_index, ensure_ascii=False, separators=(",", ":")) + "\n").encode("utf-8")

    output.mkdir(parents=True)
    (output / "source-inventory.json").write_bytes(index_bytes)
    (output / "captured-sources.json").write_bytes(capture_bytes)
    (output / "source-dependencies.json").write_bytes(dependency_bytes)
    receipt = {
        "schema": "circuitweave.release-studio-source-inventory-export/v1", "status": "PASS_RELEASE_SOURCE_AND_GENERATOR_BYTES_REHASHED",
        "modelHead": args.model_head, "modelWorkingTree": "dirty; file identities are listed in Csc capture and rechecked during export",
        "goldenCommit": args.golden_commit, "configuration": "Release", "defines": report["defines"],
        "types": len(symbols), "declarations": sum(len(x["declarations"]) for x in symbols),
        "rootCscSources": len(capture["files"]), "projectCscSources": len(source_files), "generatorOutputs": len(generated_index),
        "sourceFilesRehashed": len(source_files), "generatedFilesRehashed": len(generated_index),
        "allRoles": "unclassified", "hwirElaboratedTypes": 0,
        "inputs": [{"path": str(path.resolve()), "sha256": sha(path.read_bytes()), "bytes": path.stat().st_size}
                   for path in (args.semantic_report, args.source_capture, args.project_graph, args.generator_manifest, args.csc_closure, args.independent_check)],
        "outputs": {name: {"sha256": sha((output / name).read_bytes()), "bytes": (output / name).stat().st_size}
                    for name in ("source-inventory.json", "captured-sources.json", "source-dependencies.json")},
        "limitations": ["Independent Roslyn reconstruction, not compiler-equivalent target-time semantics.",
                        "No type has a qualified hardware role or HWIR elaboration.",
                        "No CPU, physical memory, clock/reset, RTL, or Golden equivalence is established by this inventory."],
    }
    write_json(output / "export-receipt.json", receipt)
    print(json.dumps({"status": receipt["status"], "types": len(symbols), "declarations": receipt["declarations"],
                      "sources": len(source_files), "generated": len(generated_index), "output": str(output)}))


if __name__ == "__main__":
    main()
