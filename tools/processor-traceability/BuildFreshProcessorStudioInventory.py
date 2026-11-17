#!/usr/bin/env python3
"""Build a source-inventory overlay on a bounded Processor Studio candidate.

The project retains the base candidate's HWIR/source map and replaces its small
source inventory with the full captured Roslyn replay inventory. Unmapped symbols
remain searchable source-only records with their matrix blockers.
"""
import argparse
import base64
import hashlib
import json
import shutil
from pathlib import Path


def sha(raw: bytes) -> str:
    return hashlib.sha256(raw).hexdigest()


def readj(path: Path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def dump(path: Path, value) -> bytes:
    raw = (json.dumps(value, ensure_ascii=False, separators=(",", ":")) + "\n").encode("utf-8")
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(raw)
    return raw


def main() -> None:
    p = argparse.ArgumentParser()
    p.add_argument("--replay-dir", type=Path, required=True)
    p.add_argument("--base-project", type=Path, required=True)
    p.add_argument("--output", type=Path, required=True)
    a = p.parse_args()
    replay = a.replay_dir.resolve()
    base_project = a.base_project.resolve()
    output = a.output.resolve()
    if output.exists():
        raise ValueError("Refusing to replace an existing publication directory")
    report_path = replay / "semantic-inventory-provenance-v1.json"
    capture_path = replay / "source-capture.json"
    graph_path = replay / "project-graph.json"
    matrix_path = replay / "processor-role-matrix-v1.json"
    generator_path = replay / "generator-report.json"
    receipt_path = replay / "inventory-receipt-v1.json"
    report, capture, graph, matrix, generator, receipt = [readj(x) for x in
        (report_path, capture_path, graph_path, matrix_path, generator_path, receipt_path)]
    raw_inputs = {x.name: x.read_bytes() for x in (report_path, capture_path, graph_path, matrix_path, generator_path, receipt_path)}
    hashes = {name: sha(raw) for name, raw in raw_inputs.items()}
    if (report.get("schema") != "hardwarebridge.semantic-inventory/v1" or
            report.get("disposition") != "incomplete-unqualified" or
            matrix.get("disposition") != "incomplete-unqualified" or
            capture.get("schema") != "circuitweave.msbuild-source-byte-inventory.v1" or
            report.get("sourceInventorySha256") != hashes[capture_path.name] or
            graph.get("schema") != "hardwarebridge.msbuild-project-graph/v1" or
            report.get("projectGraphSha256") != hashes[graph_path.name] or
            matrix.get("inventorySha256") != hashes[report_path.name] or
            matrix.get("projectGraphSha256") != hashes[graph_path.name] or
            generator.get("sourceInventorySha256") != hashes[capture_path.name] or
            generator.get("projectGraphSha256") != hashes[graph_path.name] or
            receipt.get("goldenCommit") != "6946ccab9d888f7dae0a4d8e18480f436138acd9"):
        raise ValueError("Replay, source capture, graph, matrix, generator report or receipt identities differ")
    captured = {str(Path(x["path"]).resolve()).casefold(): x for x in capture["files"]}
    reported = {str(Path(x["path"]).resolve()).casefold(): x for x in report["files"]}
    if set(captured) != set(reported) or len(captured) != len(capture["files"]):
        raise ValueError("Semantic inventory file set differs from captured Csc source set")
    for key, item in captured.items():
        other = reported[key]
        if (item["sha256"], item["length"]) != (other["sha256"], other["length"]):
            raise ValueError("Report/source capture byte identity mismatch: " + item["path"])
        actual = Path(item["path"]).read_bytes()
        if sha(actual) != item["sha256"] or len(actual) != item["length"]:
            raise ValueError("Current source bytes differ from captured Csc source identity: " + item["path"])
    matrix_rows = {x["symbol"]: x for x in matrix["symbols"]}
    if len(matrix_rows) != len(matrix["symbols"]) or len(matrix_rows) != len(report["types"]):
        raise ValueError("Role matrix and semantic symbol cardinalities differ")
    generated = generator["generatorProvenance"]["generated"]
    generated_by_path = {x["path"]: x for x in generated}
    report_generated = report["generatorProvenance"]["generated"]
    if len(generated_by_path) != len(generated) or set(generated_by_path) != {x["path"] for x in report_generated}:
        raise ValueError("Generator output sets differ")
    generated_files = []
    generated_index = []
    for item in generated:
        text = item["text"]
        raw = text.encode("utf-8")
        h = sha(raw)
        if h != item["sha256"] or h != next(x["sha256"] for x in report_generated if x["path"] == item["path"]):
            raise ValueError("Generated output text hash mismatch: " + item["path"])
        generated_index.append({"path": item["path"], "sha256": h, "length": len(raw), "generator": item["generator"], "hintName": item["hintName"]})
        generated_files.append({"path": item["path"], "bytes": base64.b64encode(raw).decode("ascii")})

    symbols = []
    for typ in report["types"]:
        role = matrix_rows.get(typ["symbol"])
        if role is None:
            raise ValueError("Missing role matrix entry for " + typ["symbol"])
        row = {k: typ.get(k) for k in ("symbol", "assembly", "kind", "namespace", "containingType", "metadataName", "accessibility", "attributes", "dependencies", "coverage")}
        row["declarations"] = [{k: d.get(k) for k in ("location", "memberIds", "modifiers", "attributes")} for d in typ["declarations"]]
        row["members"] = [{"id": m["id"], "kind": m["kind"], "locations": m["locations"], "symbol": m["symbol"],
                           "accessibility": m.get("accessibility"), "isStatic": m.get("isStatic", False),
                           "attributes": m.get("attributes", []), "observedDependencyCount": len(m.get("dependencies", []))} for m in typ["members"]]
        row["blockingReason"] = role.get("conditionToResolve") or "Source declaration is inventoried; hardware role and source-to-HWIR elaboration are not established."
        row["role"] = role.get("role", "unclassified")
        row["stages"] = role.get("stages", {"inventory": "observed-unqualified", "hwir": "not-mapped", "rtl": "not-mapped", "simulation": "not-mapped", "independentVerification": "not-established"})
        row["producerStageStatus"] = {
            "inventory": row["stages"].get("inventory", "observed-unqualified"),
            "hwir": row["stages"].get("hwir", "not-mapped"),
            "rtl": row["stages"].get("rtl", "not-mapped"),
            "simulation": row["stages"].get("simulation", "not-mapped"),
            "independentVerification": row["stages"].get("independentVerification", "not-established"),
            "studio": "source-inventory-published; interactive-ui-not-verified"
        }
        symbols.append(row)
    source_index = {
        "schema": "circuitweave.source-coverage-index/v1",
        "disposition": "incomplete-unqualified",
        "semanticReportSha256": hashes[report_path.name],
        "semanticReport": "semantic-inventory-provenance-v1.json (external producer evidence; SHA pinned in publication receipt)",
        "limitations": report["limitations"] + [
            "Independent Roslyn replay, not final MSBuild Csc semantic equivalence; dependency projects used root ReferencePath.",
            "Every source symbol is inventory-only except symbols explicitly mapped by the bounded base HWIR source map.",
            "No full Processor elaboration or hardware correctness is claimed."
        ],
        "project": report["project"], "configuration": report["configuration"],
        "symbols": symbols,
        "targetFramework": report["targetFramework"], "defines": report["defines"], "sdk": "11.0.100",
        "projectEvaluation": {"mode": "captured Csc source list plus unqualified Roslyn replay", "rootSourceCount": len(capture["files"]),
                              "projectGraphSha256": hashes[graph_path.name], "generatorOutputCount": len(generated)},
        "capturedSourceFiles": [{"path": f["path"], "sha256": f["sha256"], "length": f["length"], "status": "captured"} for f in capture["files"]],
        "generatedSourceFiles": generated_index,
        "generatedSourceProvenance": {"path": report["generatorProvenance"]["path"], "sha256": report["generatorProvenance"]["sha256"],
            "manifestSha256": hashes[generator_path.name], "status": "opt-in-unqualified"},
        "captureVerification": {"schema": "circuitweave.source-capture-check/v1", "status": "producer-reported-listed-inputs-match",
            "semanticReportSha256": hashes[report_path.name], "sourceCaptureSha256": hashes[capture_path.name],
            "projectGraphSha256": hashes[graph_path.name], "scope": "Listed root source bytes were SHA256 re-read at publication time; this is not a historical compile-time proof or qualified semantic closure.",
            "rootProject": "matched", "checkedFiles": len(capture["files"]), "generatorOutputsChecked": len(generated)}
    }
    index_bytes = (json.dumps(source_index, ensure_ascii=False, separators=(",", ":")) + "\n").encode("utf-8")
    source_bundle = {"schema": "circuitweave.captured-sources/v1", "inventorySha256": sha(index_bytes),
                     "files": [], "generatedFiles": generated_files}
    for item in capture["files"]:
        raw = Path(item["path"]).read_bytes()
        source_bundle["files"].append({"path": item["path"], "bytes": base64.b64encode(raw).decode("ascii")})
    capture_bytes = (json.dumps(source_bundle, ensure_ascii=False, separators=(",", ":")) + "\n").encode("utf-8")

    base = readj(base_project)
    old_snapshot_ids = {Path(x["relativePath"]).parts[1] for x in base["artifacts"]}
    if len(old_snapshot_ids) != 1:
        raise ValueError("Base Studio project must point to exactly one immutable snapshot")
    old_id = next(iter(old_snapshot_ids))
    base_files = {}
    for artifact in base["artifacts"]:
        rel = Path(artifact["relativePath"])
        src = base_project.parent / rel
        raw = src.read_bytes()
        if len(raw) != artifact["byteLength"] or sha(raw) != artifact["sha256"]:
            raise ValueError("Base Studio artifact digest mismatch: " + artifact["id"])
        base_files[rel.name] = raw
    source_map = json.loads(base_files["source-map.json"])
    source_map["snapshotId"] = "hybridcpu-processor-source-inventory-smt-rank-overlay-v1"
    core_id = {"baseProjectSha256": sha(base_project.read_bytes()), "oldSnapshotId": old_id,
               "sourceCaptureSha256": hashes[capture_path.name], "semanticInventorySha256": hashes[report_path.name],
               "roleMatrixSha256": hashes[matrix_path.name], "generatorReportSha256": hashes[generator_path.name]}
    snapshot_id = sha(json.dumps(core_id, sort_keys=True, separators=(",", ":")).encode())
    source_map["snapshotId"] = "hybridcpu-processor-source-inventory-smt-rank-overlay-v1"
    source_map_bytes = (json.dumps(source_map, ensure_ascii=False, separators=(",", ":")) + "\n").encode("utf-8")
    for artifact in base["artifacts"]:
        filename = Path(artifact["relativePath"]).name
        if artifact["kind"] == "sourceInventory":
            base_files[filename] = index_bytes
        elif artifact["kind"] == "capturedSources":
            base_files[filename] = capture_bytes
        elif artifact["kind"] == "sourceMap":
            base_files[filename] = source_map_bytes
    base_files["processor-role-matrix.json"] = raw_inputs[matrix_path.name]

    publication_receipt = {
        "schema": "circuitweave.processor-studio-source-inventory-publication/v1",
        "disposition": "incomplete-unqualified-source-inventory-with-bounded-hwir-overlay",
        "snapshotId": snapshot_id, "goldenCommit": receipt["goldenCommit"], "modelHead": receipt["modelHead"],
        "modelTree": receipt["modelTree"], "rootProject": report["project"], "configuration": report["configuration"],
        "sourceSymbols": len(symbols), "capturedRootSources": len(capture["files"]), "generatorOutputs": len(generated),
        "boundedBaseProjectId": base["projectId"], "sourceMapCompleteness": source_map.get("completeness"),
        "inputEvidence": [{"path": str(path), "sha256": hashes[path.name], "byteLength": len(raw_inputs[path.name])}
                          for path in (report_path, capture_path, graph_path, matrix_path, generator_path, receipt_path)],
        "limitations": ["Roslyn replay is independent and unqualified; not target-time semantic equivalence.",
                        "Base HWIR/RTL remains the bounded SMT rank candidate and rank4 is undefined in pinned Golden.",
                        "The Studio source inventory is full for captured source symbols, but most symbols are not elaborated.",
                        "The source map is partial and maps only the base candidate's source-bound graph nodes."]
    }
    base_files["processor-inventory-publication-receipt.json"] = (json.dumps(publication_receipt, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    artifact_ids = {x["id"] for x in base["artifacts"]}
    if "processor-role-matrix" in artifact_ids or "processor-inventory-publication-receipt" in artifact_ids:
        raise ValueError("Base project already contains Processor inventory evidence IDs")
    new_artifacts = []
    for name in ("processor-role-matrix.json", "processor-inventory-publication-receipt.json"):
        aid = name.removesuffix(".json")
        new_artifacts.append({"id": aid, "kind": "candidateRunProvenance",
            "relativePath": f"snapshots/{snapshot_id}/{name}", "sha256": sha(base_files[name]),
            "byteLength": len(base_files[name]), "mediaType": "application/json"})
    new_project = dict(base)
    new_project["projectId"] = "hybridcpu-processor-source-inventory-smt-rank-overlay-v1"
    new_project["title"] = "HybridCPU full captured source inventory + bounded SMT rank candidate (INCOMPLETE — NOT VERIFIED)"
    artifacts = []
    for artifact in base["artifacts"]:
        item = dict(artifact)
        filename = Path(item["relativePath"]).name
        if item["kind"] == "sourceInventory":
            raw = index_bytes
        elif item["kind"] == "capturedSources":
            raw = capture_bytes
        elif item["kind"] == "sourceMap":
            raw = source_map_bytes
        else:
            raw = base_files[filename]
        item["relativePath"] = f"snapshots/{snapshot_id}/{filename}"
        item["sha256"] = sha(raw)
        item["byteLength"] = len(raw)
        artifacts.append(item)
    artifacts.extend(new_artifacts)
    new_project["artifacts"] = artifacts

    output.mkdir(parents=True)
    snapshot_dir = output / "snapshots" / snapshot_id
    snapshot_dir.mkdir(parents=True)
    for name, raw in base_files.items():
        (snapshot_dir / name).write_bytes(raw)
    manifest = {"schema": "circuitweave.processor-studio-publication-manifest/v1", "snapshotId": snapshot_id,
                "studioProjectId": new_project["projectId"], "artifactCount": len(artifacts),
                "artifacts": [{"id": x["id"], "kind": x["kind"], "path": x["relativePath"], "sha256": x["sha256"], "byteLength": x["byteLength"]} for x in artifacts],
                "publicationReceiptSha256": sha(base_files["processor-inventory-publication-receipt.json"])}
    manifest_raw = (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    (snapshot_dir / "publication-manifest.json").write_bytes(manifest_raw)
    new_project["artifacts"].append({"id": "processor-publication-manifest", "kind": "candidateRunProvenance",
        "relativePath": f"snapshots/{snapshot_id}/publication-manifest.json", "sha256": sha(manifest_raw),
        "byteLength": len(manifest_raw), "mediaType": "application/json"})
    # The stable pointer is published last, after all immutable snapshot bytes exist.
    project_raw = (json.dumps(new_project, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    (output / "studio.project.json").write_bytes(project_raw)
    print(json.dumps({"status": "published-incomplete-source-inventory", "project": str(output / "studio.project.json"),
                      "snapshotId": snapshot_id, "symbols": len(symbols), "capturedRootSources": len(capture["files"]),
                      "generatedSources": len(generated), "artifacts": len(artifacts), "sourceMap": source_map.get("completeness")}, indent=2))


if __name__ == "__main__":
    main()
