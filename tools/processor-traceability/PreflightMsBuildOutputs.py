#!/usr/bin/env python3
"""Evaluate a project-reference graph without running targets and reject output escapes."""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import pathlib
import subprocess
import sys
from collections import deque
from datetime import datetime, timezone


def sha(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def prop_arg(name: str, value: str) -> str:
    # MSBuild uses semicolons to split command-line properties. Percent encoding
    # preserves semicolons that belong to the HybridCpuIseProjectReferenceProperties value.
    return f"-p:{name}={value.replace(';', '%3B')}"


def run_json(command: list[str], cwd: pathlib.Path) -> dict:
    result = subprocess.run(command, cwd=cwd, stdout=subprocess.PIPE,
                            stderr=subprocess.PIPE, text=True, encoding="utf-8")
    if result.returncode:
        raise RuntimeError(f"MSBuild evaluation failed for {cwd}: {result.stderr[-4000:]}")
    return json.loads(result.stdout)


def normalize_output(value: str, project_dir: pathlib.Path) -> pathlib.Path:
    value = value.strip().strip('"')
    if not value or "$(" in value or "%(" in value:
        raise ValueError(f"Unresolved output property: {value!r}")
    path = pathlib.Path(value)
    return (path if path.is_absolute() else project_dir / path).resolve()


def is_within(path: pathlib.Path, root: pathlib.Path) -> bool:
    try:
        return os.path.commonpath([str(path).casefold(), str(root).casefold()]) == str(root).casefold()
    except ValueError:
        return False


def parse_props(text: str) -> dict[str, str]:
    text = text.replace("%3B", ";").replace("%3b", ";")
    result = {}
    for part in text.split(";"):
        if "=" in part:
            key, value = part.split("=", 1)
            result[key.strip()] = value.strip()
    return result


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--root-project", type=pathlib.Path, required=True)
    ap.add_argument("--artifacts-root", type=pathlib.Path, required=True)
    ap.add_argument("--output", type=pathlib.Path, required=True)
    a = ap.parse_args()
    root_project = a.root_project.resolve(strict=True)
    artifact_root = a.artifacts_root.resolve()
    ise_root = artifact_root / "ise"
    shadow_root = artifact_root / "shadow"
    ise_reference_props = f"DefineTestSupport=true;HybridCpuTestArtifactsRoot={ise_root}"
    base = {
        "ArtifactsPath": str(artifact_root),
        "HybridCpuTestArtifactsRoot": str(ise_root),
        "ShadowFrontendArtifactsRoot": str(shadow_root),
        "HybridCpuIseProjectReferenceProperties": ise_reference_props,
        "Configuration": "Debug",
        "DefineTestSupport": "true",
    }
    queue = deque([(root_project, base, None)])
    visited: set[tuple[str, tuple[tuple[str, str], ...]]] = set()
    records = []
    escapes = []
    while queue:
        project, props, edge = queue.popleft()
        key = (str(project).casefold(), tuple(sorted(props.items())))
        if key in visited:
            continue
        visited.add(key)
        prop_cmd = [prop_arg(k, v) for k, v in props.items()]
        queried = run_json(["dotnet", "msbuild", str(project),
                            "-getProperty:MSBuildProjectName,OutputPath,BaseOutputPath,BaseIntermediateOutputPath,MSBuildProjectExtensionsPath,ArtifactsPath,IntermediateOutputPath",
                            *prop_cmd], project.parent)
        values = queried.get("Properties", {})
        output_paths = {}
        for key_name in ("OutputPath", "BaseIntermediateOutputPath", "MSBuildProjectExtensionsPath", "IntermediateOutputPath"):
            raw = values.get(key_name)
            if raw:
                normalized = normalize_output(raw, project.parent)
                output_paths[key_name] = str(normalized)
                if not is_within(normalized, artifact_root):
                    escapes.append({"project": str(project), "property": key_name,
                                    "value": raw, "resolved": str(normalized), "via": edge})
        records.append({"project": str(project), "projectName": values.get("MSBuildProjectName"),
                        "properties": {k: values.get(k) for k in ("OutputPath", "BaseIntermediateOutputPath", "MSBuildProjectExtensionsPath", "IntermediateOutputPath", "ArtifactsPath", "HybridCpuTestArtifactsRoot", "ShadowFrontendArtifactsRoot", "HybridCpuIseProjectReferenceProperties")},
                        "resolvedOutputPaths": output_paths, "incomingEdge": edge})

        items = run_json(["dotnet", "msbuild", str(project), "-getItem:ProjectReference", *prop_cmd], project.parent)
        for item in items.get("Items", {}).get("ProjectReference", []):
            full = item.get("FullPath")
            if not full or not full.lower().endswith(".csproj"):
                continue
            target = pathlib.Path(full).resolve()
            if not target.is_file():
                continue
            child_props = dict(props)
            for name in item.get("GlobalPropertiesToRemove", "").replace(",", ";").split(";"):
                child_props.pop(name.strip(), None)
            child_props.update(parse_props(item.get("AdditionalProperties", "")))
            for name in item.get("UndefineProperties", "").replace(",", ";").split(";"):
                child_props.pop(name.strip(), None)
            queue.append((target, child_props, {"from": str(project), "include": item.get("Identity"),
                                               "removed": item.get("GlobalPropertiesToRemove", ""),
                                               "additional": item.get("AdditionalProperties", "")}))

    payload = {
        "schema": "circuitweave.msbuild-output-preflight/v1",
        "status": "FAIL_OUTPUT_ESCAPE" if escapes else "PASS_EVALUATION_ONLY_ALL_OUTPUTS_WITHIN_PRODUCER",
        "createdAtUtc": datetime.now(timezone.utc).isoformat(),
        "rootProject": str(root_project),
        "artifactsRoot": str(artifact_root),
        "goldenModelCommit": "1bfe41a49cf11c80fa6c6aee87accb54b78b331f",
        "globalProperties": base,
        "evaluationMethod": "dotnet msbuild -getProperty and -getItem only; no targets/build/restore executed",
        "projectsEvaluated": len(records),
        "projectRecords": records,
        "outputEscapes": escapes,
        "limitations": [
            "Preflight evaluates ProjectReference global-property removal and AdditionalProperties, but does not execute custom targets or observe arbitrary Exec/file writes.",
            "A build may run only if this status passes and a separate static audit confirms every custom target write is parameterized by these evaluated roots.",
        ],
    }
    dest = a.output.resolve()
    dest.parent.mkdir(parents=True, exist_ok=True)
    dest.write_text(json.dumps(payload, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"status": payload["status"], "projectsEvaluated": len(records),
                      "outputEscapes": len(escapes), "output": str(dest)}))
    if escapes:
        sys.exit(2)


if __name__ == "__main__":
    main()
