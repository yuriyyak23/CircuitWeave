"""Export a replay's active Roslyn symbols as the semantic inventory schema."""
import argparse
import hashlib
import json
from pathlib import Path


def sha256(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def export(replay_path: Path, capture_path: Path, generator_report_path: Path | None = None):
    replay = json.loads(replay_path.read_text(encoding="utf-8"))
    capture = json.loads(capture_path.read_text(encoding="utf-8"))
    if replay.get("schema") != "circuitweave.project-reference-roslyn-replay/v1":
        raise ValueError("unsupported Roslyn replay schema")
    if replay.get("rootCaptureSha256") != sha256(capture_path):
        raise ValueError("replay and captured root source identity differ")
    if replay.get("projectGraphSha256") is None or replay["rootObservation"].get("completeness", {}).get("complete") is not True:
        raise ValueError("replay lacks complete named-type traversal")
    root = replay["rootObservation"]
    generator = root.get("generatorObservation")
    if root.get("generatorExecuted") and not generator:
        raise ValueError("generator execution is missing from replay")
    if generator:
        if generator.get("failures") or generator.get("compilationErrors"):
            raise ValueError("generator execution has failures or compilation errors")
        generated = {item["hintName"]: item for item in generator.get("generatedSources", [])}
        if len(generated) != generator.get("outputCount"):
            raise ValueError("generator text set does not match output count")
    types = []
    for item in root["types"]:
        declarations = []
        for declaration in item["declarations"]:
            declarations.append({
                "location": {
                    "file": declaration["path"], "startLine": declaration["line"],
                    "startColumn": declaration["column"], "endLine": declaration["endLine"],
                    "endColumn": declaration["endColumn"],
                },
                "provenance": declaration["provenance"],
                "modifiers": declaration["modifiers"],
                "attributes": declaration["attributes"],
                "memberIds": declaration["memberIds"],
            })
        types.append({
            "id": item["id"], "symbol": item["symbol"], "assembly": item["assembly"],
            "metadataName": item["metadataName"], "namespace": item["namespaceName"],
            "accessibility": item["accessibility"], "coverage": item["coverage"],
            "kind": item["kind"], "containingType": item.get("containingTypeId"),
            "declarations": declarations, "attributes": item["attributes"],
            "dependencies": item["dependencies"], "members": [
                {**member, "locations": [
                    {"file": loc["path"], "startLine": loc["line"], "startColumn": loc["column"],
                     "endLine": loc["endLine"], "endColumn": loc["endColumn"]}
                    for loc in member["locations"]
                ]}
                for member in item["members"]
            ],
        })
    properties = capture["properties"]
    generator_provenance = None
    if generator_report_path is not None:
        report = json.loads(generator_report_path.read_text(encoding="utf-8"))
        if report.get("schema") != "hardwarebridge.semantic-inventory/v1" or report.get("sourceInventorySha256") != sha256(capture_path) or report.get("projectGraphSha256") != replay.get("projectGraphSha256"):
            raise ValueError("captured generator report identity differs from replay inputs")
        provenance = report.get("generatorProvenance")
        if not provenance or sha256(Path(provenance["path"])) != provenance.get("sha256"):
            raise ValueError("captured generator assembly missing or stale")
        outputs = provenance.get("generated", [])
        if not outputs:
            raise ValueError("captured generator report has no outputs")
        for source in outputs:
            if hashlib.sha256(source["text"].encode("utf-8")).hexdigest() != source.get("sha256"):
                raise ValueError("captured generated text hash mismatch")
        generator_provenance = {**provenance, "status": "msbuild-captured-output-unqualified-execution", "reportSha256": sha256(generator_report_path)}
    if generator:
        generated_sources = generator["generatedSources"]
        if not generated_sources:
            raise ValueError("generator run did not retain generated source texts")
        primary_generator = generated_sources[0]
        generator_provenance = {
            "path": primary_generator["generatorAssembly"],
            "sha256": primary_generator["generatorAssemblySha256"],
            "manifestSha256": generator["globalOptionsManifestSha256"],
            "status": "opt-in-unqualified",
            "discoverySha256": generator["discoverySha256"],
            "globalOptionsManifestSha256": generator["globalOptionsManifestSha256"],
            "analyzers": generator["analyzerAssemblies"],
            "generated": [
                {"path": source["hintName"], "generator": source["generator"],
                 "hintName": source["hintName"], "text": source["text"], "sha256": source["sha256"]}
                for source in generated_sources
            ],
        }
    capture_files = capture["files"]
    return {
        "schema": "hardwarebridge.semantic-inventory/v1",
        "disposition": "incomplete-unqualified",
        "sourceInventorySha256": replay["rootCaptureSha256"],
        "projectGraphSha256": replay["projectGraphSha256"],
        "project": capture["project"],
        "configuration": properties["Configuration"],
        "targetFramework": properties["TargetFramework"],
        "defines": properties["DefineConstants"].split(";"),
        "rootAssembly": properties["AssemblyName"],
        "languageVersion": properties["LangVersion"],
        "roslynVersion": replay["roslynVersion"],
        "defines": properties["DefineConstants"].split(";"),
        "globalUsings": capture.get("globalUsings", []),
        "projectReferences": capture.get("projectReferences", []),
        "generatorProvenance": generator_provenance,
        "generatorObservation": generator,
        "files": [{"path": source["path"], "sha256": source["sha256"], "length": source["length"]} for source in capture_files],
        "runtimeMetadataReferences": replay["runtimeMetadataReferences"],
        "projectDiagnostics": [{"project": project["project"], "diagnostics": project["diagnostics"]} for project in replay["projects"]],
        "limitations": [
            "Complete named-type inventory only within the recorded source/project/reference/generator replay.",
            "Not a final MSBuild Csc invocation; per-file analyzer config and full compiler command line are not represented.",
            "No source-to-HWIR elaboration or independent RTL equivalence is established by inventory."
        ],
        "diagnostics": root["diagnostics"],
        "types": types,
    }


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("replay", type=Path)
    parser.add_argument("capture", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--generator-report", type=Path)
    args = parser.parse_args()
    inventory = export(args.replay, args.capture, args.generator_report)
    with args.output.open("x", encoding="utf-8") as stream:
        json.dump(inventory, stream, ensure_ascii=False, indent=2)
    print(f"Exported {len(inventory['types'])} source/generated types")
