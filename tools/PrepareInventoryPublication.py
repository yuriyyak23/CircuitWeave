"""Project fresh semantic observations into the existing publication reader contract.

Historical filenames are required by the existing smoke publication adapter, not
revision claims. The receipt pins every actual input/output byte sequence.
"""
import argparse
import hashlib
import json
from pathlib import Path


def sha(raw):
    return hashlib.sha256(raw).hexdigest()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("inputs", type=Path, help="Directory containing fresh semantic-inventory, source-bytes, project-graph and msbuild-imports JSON")
    parser.add_argument("output", type=Path, help="New publication input directory")
    args = parser.parse_args()
    source = args.inputs.resolve()
    output = args.output.resolve()
    if output.exists():
        raise ValueError("Refusing existing output directory")
    names = ("semantic-inventory.json", "source-bytes.json", "project-graph.json", "msbuild-imports.json")
    raw = {name: (source / name).read_bytes() for name in names}
    report, capture, graph, imports = (json.loads(raw[name]) for name in names)
    if (report["schema"] != "hardwarebridge.semantic-inventory/v1" or report["disposition"] != "incomplete-unqualified"
            or graph["schema"] != "hardwarebridge.msbuild-project-graph/v1"
            or imports["schema"] != "hardwarebridge.msbuild-import-graph/v1"
            or report["sourceInventorySha256"] != sha(raw["source-bytes.json"])
            or graph["rootInventorySha256"] != sha(raw["source-bytes.json"])
            or report["projectGraphSha256"] != sha(raw["project-graph.json"])
            or imports["projectGraphSha256"] != sha(raw["project-graph.json"])):
        raise ValueError("Input identities/dispositions differ")
    symbols = []
    for symbol in report["types"]:
        row = {field: symbol[field] for field in ("symbol", "assembly", "kind", "namespace", "containingType", "metadataName", "accessibility", "attributes", "dependencies", "coverage")}
        row["declarations"] = [{field: declaration[field] for field in ("location", "memberIds", "modifiers", "attributes")} for declaration in symbol["declarations"]]
        row["members"] = [dict({field: member[field] for field in ("id", "kind", "locations", "symbol", "accessibility", "isStatic", "attributes")},
                                observedDependencyCount=len(member["dependencies"])) for member in symbol["members"]]
        row["blockingReason"] = "Complete hardware role and source-to-HWIR elaboration have not been established."
        symbols.append(row)
    index = {"schema": "circuitweave.source-coverage-index/v1", "disposition": "incomplete-unqualified",
             "semanticReportSha256": sha(raw["semantic-inventory.json"]), "semanticReport": "hybridcpu-debug-member-dependencies-v3.json",
             "limitations": report["limitations"], "project": report["project"], "configuration": report["configuration"], "symbols": symbols}
    strings, ids, records = [], {}, []

    def intern(value):
        if not isinstance(value, str) or not value or len(value) > 8192:
            raise ValueError("Invalid dependency text")
        if value not in ids:
            ids[value] = len(strings)
            strings.append(value)
        return ids[value]

    edge_count = 0
    for symbol in report["types"]:
        for member in symbol["members"]:
            edges = []
            for dependency in member["dependencies"]:
                loc = dependency["firstLocation"]
                edges.append([intern(dependency["kind"]), intern(dependency["target"]), intern(dependency["targetDisplay"]),
                              intern(dependency["targetAssembly"]), intern(loc["file"]), loc["startLine"], loc["startColumn"], loc["endLine"], loc["endColumn"]])
                edge_count += 1
            if edges:
                records.append([intern(symbol["assembly"]), intern(symbol["symbol"]), intern(member["id"]), edges])
    dependencies = {"schema": "circuitweave.source-dependency-index/v1", "disposition": "incomplete-unqualified",
                    "semanticReportSha256": sha(raw["semantic-inventory.json"]),
                    "scope": "Observed bound references only; dynamic, implicit and dataflow edges may be missing. Not hardware connectivity.",
                    "strings": strings, "members": records, "edgeCount": edge_count}
    output.mkdir(parents=True)
    mapping = dict(zip(names, ("hybridcpu-debug-member-dependencies-v3.json", "hybridcpu-debug-source-bytes-v3.json", "hybridcpu-debug-project-graph-v3.json", "hybridcpu-debug-msbuild-import-graph-v1.json")))
    for name, target in mapping.items():
        (output / target).write_bytes(raw[name])
    for name, document in (("hybridcpu-debug-source-coverage-index-v40.json", index), ("hybridcpu-debug-dependency-index-v2.json", dependencies)):
        (output / name).write_text(json.dumps(document, ensure_ascii=False, separators=(",", ":")), encoding="utf-8")
    receipt = {"schema": "circuitweave.fresh-inventory-publication-inputs/v1", "disposition": "incomplete-unqualified",
               "scope": "Exact compact projection; legacy adapter filenames carry no revision meaning. Publisher revalidates source, imports and dependency observations.",
               "sourceDirectory": str(source), "types": len(symbols), "memberDependencyEdges": edge_count,
               "inputs": [{"path": str(source / name), "sha256": sha(data)} for name, data in raw.items()],
               "outputs": [{"name": path.name, "sha256": sha(path.read_bytes()), "byteLength": path.stat().st_size} for path in sorted(output.iterdir())],
               "toolSha256": sha(Path(__file__).read_bytes())}
    (output / "preparation-receipt.json").write_text(json.dumps(receipt, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"Prepared {len(symbols)} unqualified source symbols and {edge_count} dependency observations: {output}")


if __name__ == "__main__":
    main()
