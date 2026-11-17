#!/usr/bin/env python3
"""Independently verify a Release Studio inventory export and dependency index."""
from __future__ import annotations

import argparse
import base64
import hashlib
import json
from pathlib import Path


def sha(raw: bytes) -> str:
    return hashlib.sha256(raw).hexdigest()


def read_json(path: Path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--export-dir", required=True, type=Path)
    parser.add_argument("--semantic-report", required=True, type=Path)
    parser.add_argument("--source-capture", required=True, type=Path)
    parser.add_argument("--project-graph", required=True, type=Path)
    parser.add_argument("--csc-closure", required=True, type=Path)
    parser.add_argument("--generator-manifest", required=True, type=Path)
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()

    export = args.export_dir.resolve()
    index_bytes = (export / "source-inventory.json").read_bytes()
    capture_bytes = (export / "captured-sources.json").read_bytes()
    dependency_bytes = (export / "source-dependencies.json").read_bytes()
    index = json.loads(index_bytes)
    bundle = json.loads(capture_bytes)
    dependencies = json.loads(dependency_bytes)
    report = read_json(args.semantic_report)
    source_capture = read_json(args.source_capture)
    project_graph = read_json(args.project_graph)
    closure = read_json(args.csc_closure)
    generator = read_json(args.generator_manifest)

    if index.get("schema") != "circuitweave.source-coverage-index/v1" or index.get("disposition") != "incomplete-unqualified":
        raise ValueError("invalid source coverage index")
    if index.get("configuration") != "Release" or len(index.get("symbols", [])) != 3183:
        raise ValueError("Release inventory cardinality/configuration mismatch")
    if (index.get("semanticReportSha256") != sha(args.semantic_report.read_bytes()) or
            bundle.get("schema") != "circuitweave.captured-sources/v1" or
            bundle.get("inventorySha256") != sha(index_bytes)):
        raise ValueError("inventory/captured-source identity mismatch")
    verification = index.get("captureVerification", {})
    if (project_graph.get("schema") != "hardwarebridge.msbuild-project-graph/v1" or
            report.get("projectGraphSha256") != sha(args.project_graph.read_bytes()) or
            project_graph.get("rootInventorySha256") != sha(args.source_capture.read_bytes()) or
            verification.get("projectGraphSha256") != sha(args.project_graph.read_bytes())):
        raise ValueError("project graph/source capture identity mismatch")
    if (dependencies.get("schema") != "circuitweave.source-dependency-index/v1" or
            dependencies.get("disposition") != "incomplete-unqualified" or
            dependencies.get("semanticReportSha256") != sha(args.semantic_report.read_bytes())):
        raise ValueError("dependency index identity mismatch")
    if (len(bundle.get("files", [])) != 1239 or len(bundle.get("generatedFiles", [])) != 50 or
            len(index.get("capturedSourceFiles", [])) != 1239 or len(index.get("generatedSourceFiles", [])) != 50):
        raise ValueError("captured source/generator file cardinality mismatch")

    root_captured = {str(Path(x["path"]).resolve()).casefold(): x for x in source_capture["files"]}
    closure_sources = {}
    for project in closure.get("projects", []):
        for item in project.get("inputs", {}).get("Sources", []):
            key = str(Path(item["path"]).resolve()).casefold()
            if key in closure_sources:
                raise ValueError("duplicate project Csc source path: " + item["path"])
            closure_sources[key] = {**item, "projectName": project["projectName"]}
    bundle_files = {str(Path(x["path"]).resolve()).casefold(): x for x in bundle["files"]}
    indexed_files = {str(Path(x["path"]).resolve()).casefold(): x for x in index["capturedSourceFiles"]}
    if len(root_captured) != 1138 or len(closure_sources) != 1239 or set(closure_sources) != set(bundle_files) or set(closure_sources) != set(indexed_files):
        raise ValueError("Release six-project source path set differs")
    if not set(root_captured).issubset(closure_sources):
        raise ValueError("root source capture is not a subset of project Csc sources")
    for key, expected in closure_sources.items():
        indexed = indexed_files[key]
        data = base64.b64decode(bundle_files[key]["bytes"], validate=True)
        expected_length = expected.get("length", expected.get("bytes"))
        if (sha(data), len(data)) != (expected["sha256"], expected_length):
            raise ValueError("captured project source content differs: " + expected["path"])
        if (indexed["sha256"], indexed["length"]) != (expected["sha256"], expected_length):
            raise ValueError("source index byte identity differs: " + expected["path"])

    generated_capture = {x["path"].replace("\\", "/").rsplit("/generated/", 1)[-1]: x
                         for x in source_capture["generatedSources"]}
    generated_manifest = {x["path"]: x for x in generator["files"]}
    generated_bundle = {x["path"]: x for x in bundle["generatedFiles"]}
    generated_index = {x["path"]: x for x in index["generatedSourceFiles"]}
    if not (set(generated_capture) == set(generated_manifest) == set(generated_bundle) == set(generated_index)):
        raise ValueError("generated source path sets differ")
    generated_text_digest_by_relpath = {}
    for path, expected in generated_manifest.items():
        data = base64.b64decode(generated_bundle[path]["bytes"], validate=True)
        if (sha(data), len(data)) != (expected["sha256"], expected["bytes"]):
            raise ValueError("generated source content differs: " + path)
        generated_text_digest_by_relpath[path] = sha(data.removeprefix(b"\xef\xbb\xbf"))
        if (generated_index[path]["sha256"], generated_index[path]["length"]) != (expected["sha256"], expected["bytes"]):
            raise ValueError("generated source index differs: " + path)

    report_types = {x["symbol"]: x for x in report["types"]}
    index_types = {x["symbol"]: x for x in index["symbols"]}
    if set(report_types) != set(index_types):
        raise ValueError("Roslyn type sets differ")
    source_digest_by_path = {key: item["sha256"] for key, item in closure_sources.items()}
    for symbol, source_type in report_types.items():
        projected = index_types[symbol]
        for field in ("assembly", "kind", "namespace", "containingType", "metadataName", "accessibility", "attributes", "dependencies"):
            if source_type.get(field) != projected.get(field):
                raise ValueError(f"type field {field} differs: {symbol}")
        if len(source_type["declarations"]) != len(projected["declarations"]):
            raise ValueError("declaration/partial-part count differs: " + symbol)
        for source_decl, projected_decl in zip(source_type["declarations"], projected["declarations"]):
            for field in ("location", "memberIds", "modifiers", "attributes"):
                if source_decl.get(field) != projected_decl.get(field):
                    raise ValueError(f"declaration field {field} differs: {symbol}")
            provenance = source_decl.get("provenance") or {}
            if projected_decl.get("provenance") != {"origin": provenance.get("origin", "captured-source")}:
                raise ValueError("declaration provenance origin differs: " + symbol)
            location_path = source_decl["location"]["file"]
            if provenance.get("origin") == "generated-source-text":
                normalized = location_path.replace("\\", "/")
                if "/generated/" not in normalized:
                    raise ValueError("generated declaration path is not in captured generated tree: " + location_path)
                relative = normalized.rsplit("/generated/", 1)[1]
                if generated_text_digest_by_relpath.get(relative) != provenance.get("textUtf8Sha256"):
                    raise ValueError("generated declaration provenance hash differs: " + symbol)
            else:
                source_key = str(Path(location_path).resolve()).casefold()
                if source_digest_by_path.get(source_key) != provenance.get("sourceSha256"):
                    raise ValueError("captured-source declaration provenance hash differs: " + symbol)
        if len(source_type["members"]) != len(projected["members"]):
            raise ValueError("member count differs: " + symbol)
        for source_member, projected_member in zip(source_type["members"], projected["members"]):
            expected_member = {
                "id": source_member["id"], "kind": source_member["kind"], "symbol": source_member["symbol"],
                "locations": source_member["locations"], "accessibility": source_member.get("accessibility"),
                "isStatic": source_member.get("isStatic", False), "attributes": source_member.get("attributes", []),
                "observedDependencyCount": len(source_member.get("dependencies", [])),
            }
            if expected_member != projected_member:
                raise ValueError("member metadata/location/attribute/dependency cardinality differs: " + source_member["id"])
        if projected["role"] != "unclassified" or projected["stages"]["hwir"] != "not-mapped":
            raise ValueError("unqualified role incorrectly promoted: " + symbol)

    strings = dependencies["strings"]
    rows = dependencies["members"]
    cursor = 0
    edge_count = 0
    for source_type in report["types"]:
        for member in source_type["members"]:
            expected_edges = member["dependencies"]
            if not expected_edges:
                continue
            if cursor >= len(rows):
                raise ValueError("dependency rows truncated")
            row = rows[cursor]
            cursor += 1
            if (len(row) != 4 or strings[row[0]] != source_type["assembly"] or
                    strings[row[1]] != source_type["symbol"] or strings[row[2]] != member["id"] or
                    len(row[3]) != len(expected_edges)):
                raise ValueError("dependency owner/member/edge count differs")
            for actual, expected in zip(row[3], expected_edges):
                loc = expected["firstLocation"]
                values = [expected["kind"], expected["target"], expected["targetDisplay"], expected["targetAssembly"], loc["file"]]
                if len(actual) != 9 or [strings[actual[n]] for n in range(5)] != values or actual[5:] != [loc["startLine"], loc["startColumn"], loc["endLine"], loc["endColumn"]]:
                    raise ValueError("dependency edge differs from Roslyn report")
                edge_count += 1
    if cursor != len(rows) or edge_count != dependencies["edgeCount"]:
        raise ValueError("dependency index is incomplete or contains extra rows")

    receipt = {
        "schema": "circuitweave.release-studio-inventory-independent-check/v1",
        "status": "PASS_RELEASE_INVENTORY_CAPTURE_AND_DEPENDENCY_RECONCILIATION",
        "configuration": "Release", "types": len(index_types),
        "declarations": sum(len(x["declarations"]) for x in index_types.values()),
        "members": sum(len(x["members"]) for x in index_types.values()),
        "rootSources": len(root_captured), "projectSources": len(bundle_files), "generatedSources": len(generated_bundle),
        "dependencyRecords": cursor, "dependencyEdges": edge_count,
        "allHardwareRolesUnclassified": True, "hwirElaboratedTypes": 0,
        "inputSha256": {"sourceInventory": sha(index_bytes), "capturedSources": sha(capture_bytes),
                        "sourceDependencies": sha(dependency_bytes), "semanticReport": sha(args.semantic_report.read_bytes()),
                        "sourceCapture": sha(args.source_capture.read_bytes()), "projectGraph": sha(args.project_graph.read_bytes()),
                        "cscClosure": sha(args.csc_closure.read_bytes()),
                        "generatorManifest": sha(args.generator_manifest.read_bytes())},
        "limitations": ["Independent Roslyn replay projection, not target-time semantic equivalence.",
                        "Dependency observations describe software symbols, not hardware connectivity.",
                        "No source symbol is promoted to hardware role or HWIR elaboration."],
    }
    args.output.write_text(json.dumps(receipt, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"status": receipt["status"], "types": receipt["types"], "dependencyEdges": edge_count,
                      "output": str(args.output.resolve())}))


if __name__ == "__main__":
    main()
