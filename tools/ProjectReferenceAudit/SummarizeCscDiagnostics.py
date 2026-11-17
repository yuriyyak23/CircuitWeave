#!/usr/bin/env python3
"""Summarize unique compiler diagnostics from the captured MSBuild diagnostic log."""
import argparse
import collections
import hashlib
import json
import re
from pathlib import Path

LINE = re.compile(
    r"(?m)^.*?\d>([A-Z]:\\.*?\.cs)\((\d+),(\d+)\): "
    r"(warning|error) (CS\d+): (.*?) \[(.*?\.csproj)\]\r?$"
)


def sha(raw: bytes) -> str:
    return hashlib.sha256(raw).hexdigest()


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--log", type=Path, required=True)
    parser.add_argument("--build-manifest", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    raw = args.log.read_bytes()
    text = raw.decode("utf-8", errors="replace")
    unique = {}
    for path, line, column, level, code, message, project in LINE.findall(text):
        key = (path.casefold(), int(line), int(column), level, code, project.casefold(), message)
        unique[key] = {"path": path, "line": int(line), "column": int(column), "level": level,
                       "code": code, "message": message, "project": project}
    rows = sorted(unique.values(), key=lambda x: (x["project"].casefold(), x["path"].casefold(), x["line"], x["column"], x["code"]))
    manifest = json.loads(args.build_manifest.read_text(encoding="utf-8-sig"))
    expected = manifest["build"]
    counts = collections.Counter((x["project"], x["level"]) for x in rows)
    observed_errors = sum(x["level"] == "error" for x in rows)
    observed_warnings = sum(x["level"] == "warning" for x in rows)
    if observed_errors != expected["errors"] or observed_warnings != expected["warnings"]:
        raise ValueError(f"Unique diagnostic count mismatch: observed {observed_errors}/{observed_warnings}, build reports {expected}")
    by_project = {}
    by_code = collections.Counter()
    for item in rows:
        by_project.setdefault(item["project"], collections.Counter())[item["level"]] += 1
        by_code[item["code"]] += 1
    output = {
        "schema": "circuitweave.csc-diagnostic-summary/v1",
        "disposition": "captured-build-diagnostics-location-deduplicated",
        "buildLog": {"path": str(args.log.resolve()), "sha256": sha(raw), "byteLength": len(raw)},
        "buildManifest": {"path": str(args.build_manifest.resolve()), "sha256": sha(args.build_manifest.read_bytes())},
        "reported": expected,
        "observedUniqueLocations": {"errors": observed_errors, "warnings": observed_warnings},
        "byProject": [{"project": project, **dict(values)} for project, values in sorted(by_project.items())],
        "warningCodeCounts": dict(sorted(by_code.items())),
        "diagnostics": rows,
        "scope": "MSBuild Csc build diagnostic locations deduplicated by file/line/column/severity/code/project/message; does not classify hardware relevance.",
    }
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(output, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"output": str(args.output.resolve()), "errors": observed_errors, "warnings": observed_warnings,
                      "warningCodeCounts": output["warningCodeCounts"]}, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
