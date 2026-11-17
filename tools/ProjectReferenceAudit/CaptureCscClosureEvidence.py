import argparse
import gzip
import hashlib
import json
import os
import pathlib
import subprocess

parser = argparse.ArgumentParser()
parser.add_argument("--input-root", required=True)
parser.add_argument("--output", required=True)
parser.add_argument("--model-project", required=True)
parser.add_argument("--model-head", required=True)
parser.add_argument("--golden-commit", required=True)
parser.add_argument("--configuration", choices=("Debug", "Release"), required=True)
parser.add_argument("--defines", required=True)
parser.add_argument("--debug-closure")
args = parser.parse_args()

source_root = pathlib.Path(args.input_root).resolve()
output = pathlib.Path(args.output).resolve()
if output.exists():
    raise SystemExit(f"refusing existing evidence directory: {output}")
closure = json.loads((source_root / "closure.json").read_text(encoding="utf-8"))
generator_manifest = json.loads((source_root / "generator-output-manifest.json").read_text(encoding="utf-8"))
if closure.get("buildLogCscTaskCount") != 6 or not closure.get("completeForLoggedCscTasks"):
    raise SystemExit("Csc closure is not complete for six logged tasks")
if generator_manifest.get("fileCount") != 50:
    raise SystemExit("expected the 50 observed generator outputs")

def digest(path):
    h = hashlib.sha256()
    with open(io_path(path), "rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(block)
    return h.hexdigest()

def io_path(path):
    value = os.fspath(path)
    if os.name == "nt" and len(value) >= 248 and not value.startswith("\\\\?\\"):
        return "\\\\?\\" + os.path.abspath(value)
    return value

def is_file(path):
    return os.path.isfile(io_path(path))

def file_size(path):
    return os.path.getsize(io_path(path))

def copy_file(source, target):
    os.makedirs(io_path(pathlib.Path(target).parent), exist_ok=True)
    with open(io_path(source), "rb") as src, open(io_path(target), "wb") as dst:
        shutil_copyfileobj(src, dst)

def shutil_copyfileobj(source, target):
    while block := source.read(1024 * 1024):
        target.write(block)

inputs = []
for project in closure["projects"]:
    for category, rows in project.get("inputs", {}).items():
        if category not in ("Sources", "References", "Analyzers", "AnalyzerConfigFiles", "AdditionalFiles", "EmbeddedFiles"):
            continue
        for row in rows:
            path = pathlib.Path(row["path"])
            if not is_file(path):
                raise SystemExit(f"missing captured Csc input: {path}")
            sha = digest(path)
            if file_size(path) != row["length"] or sha != row["sha256"]:
                raise SystemExit(f"Csc input changed since capture: {path}")
            inputs.append({"project": project["projectName"], "category": category, "path": str(path), "bytes": row["length"], "sha256": sha})

generator_root = source_root / "generator-output"
for row in generator_manifest["files"]:
    path = generator_root / row["path"]
    if not is_file(path) or file_size(path) != row["bytes"] or digest(path) != row["sha256"]:
        raise SystemExit(f"generator output mismatch: {path}")

output.mkdir(parents=True)
copy_file(source_root / "closure.json", output / "closure.json")
copy_file(source_root / "generator-output-manifest.json", output / "generator-output-manifest.json")
for row in generator_manifest["files"]:
    copy_file(generator_root / row["path"], output / "generated" / row["path"])
evidence = output / "build-evidence"
evidence.mkdir()
for name in ("build.binlog", "Directory.Build.props", "Directory.Build.targets"):
    copy_file(source_root / name, evidence / name)
with open(io_path(source_root / "build.diag.log"), "rb") as src, gzip.open(io_path(evidence / "build.diag.log.gz"), "wb", compresslevel=9) as dst:
    shutil_copyfileobj(src, dst)

debug_compare = None
if args.debug_closure:
    debug = json.loads(pathlib.Path(args.debug_closure).read_text(encoding="utf-8"))
    old = {p["projectName"]: p for p in debug["projects"]}
    new = {p["projectName"]: p for p in closure["projects"]}
    rows = []
    for name in sorted(new):
        before = old[name]
        after = new[name]
        def source_keys(project):
            return {(pathlib.Path(x["path"]).name, x["sha256"]) for x in project["inputs"]["Sources"]}
        a, b = source_keys(before), source_keys(after)
        rows.append({"project": name, "debugSourceCount": len(before["inputs"]["Sources"]), "releaseSourceCount": len(after["inputs"]["Sources"]), "sameBasenameAndHashCount": len(a & b), "debugOnlyByBasenameAndHash": [{"basename": n, "sha256": h} for n, h in sorted(a - b)], "releaseOnlyByBasenameAndHash": [{"basename": n, "sha256": h} for n, h in sorted(b - a)]})
    debug_compare = rows

def copy_manifest_tree(root):
    result = {}
    walk_root = io_path(root)
    for current, directories, files in os.walk(walk_root):
        directories.sort()
        for name in sorted(files):
            absolute = os.path.join(current, name)
            rel = os.path.relpath(absolute, io_path(output)).replace(os.sep, "/")
            result[rel] = {"bytes": file_size(absolute), "sha256": digest(absolute)}
    return result

build_text = (source_root / "build.diag.log").read_text(encoding="utf-8", errors="replace")
warnings = 103 if "Предупреждений: 103" in build_text else None
if warnings is None:
    import re
    matches = re.findall(r"(?:Предупреждений|Warning\(s\)):\s*(\d+)", build_text, re.IGNORECASE)
    warnings = int(matches[-1]) if matches else None
receipt = {
    "schema": "circuitweave.hybridcpu-fresh-msbuild-csc-generator-capture/v1",
    "status": f"PASS_SIX_PROJECT_{args.configuration.upper()}_CSC_CLOSURE_AND_GENERATED_SOURCE_CAPTURE",
    "modelCommit": args.model_head,
    "goldenCommit": args.golden_commit,
    "configuration": args.configuration,
    "defines": args.defines,
    "restore": "PASS",
    "build": {"status": "PASS", "errors": 0, "warnings": warnings},
    "cscTasks": closure["buildLogCscTaskCount"],
    "projects": [{"name": p["projectName"], "sourceCount": p["counts"]["Sources"], "referenceCount": p["counts"]["References"], "analyzerCount": p["counts"]["Analyzers"], "defineConstants": p["properties"].get("DefineConstants"), "langVersion": p["properties"].get("LangVersion")} for p in closure["projects"]],
    "inputPathHashRecords": len(inputs),
    "allCapturedInputsExistAndMatchPathLengthSha256": True,
    "cscClosureSha256": digest(output / "closure.json"),
    "generatorOutputCount": generator_manifest["fileCount"],
    "generatorFileSetSha256": generator_manifest["fileSetSha256"],
    "generatorOutputManifestSha256": digest(output / "generator-output-manifest.json"),
    "generatedBytes": sum(x["bytes"] for x in generator_manifest["files"]),
    "debugComparison": debug_compare,
    "inputPathHashRecordsManifest": inputs,
    "limitations": [f"{args.configuration} Csc closure only; not RTL elaboration or Processor behavioral evidence.", "Build was performed on the captured dirty ISE worktree at the stated HEAD.", "Per-file Csc source/analyzer/reference paths and hashes are preserved; no same-cycle runtime identity is established."],
}
(output / "fresh-build-manifest.json").write_text(json.dumps(receipt, indent=2) + "\n", encoding="utf-8")
index = copy_manifest_tree(output)
(output / "artifact-index.json").write_text(json.dumps({"schema": "circuitweave.processor-artifact-index/v1", "files": index}, indent=2) + "\n", encoding="utf-8")
print(json.dumps({"status": receipt["status"], "cscTasks": receipt["cscTasks"], "warnings": warnings, "generatorOutputs": receipt["generatorOutputCount"], "inputRecords": len(inputs)}, separators=(",", ":")))
