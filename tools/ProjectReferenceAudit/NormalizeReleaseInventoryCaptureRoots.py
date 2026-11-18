#!/usr/bin/env python3
"""Normalize only captured generated/SDK output roots before Studio inventory comparison.

All semantic fields and source byte identities are preserved. Generated output roots
are mapped by generator+hintName+SHA-256+length; SDK obj sources are mapped by
project+basename+SHA-256+length. Both current and prior captured bytes are rehashed.
"""
import argparse
import hashlib
import json
import os
from pathlib import Path, PurePosixPath, PureWindowsPath


def read_bytes(path: Path) -> bytes:
    value = str(Path(path).resolve())
    if os.name == "nt" and len(value) >= 248 and not value.startswith("\\\\?\\"):
        value = "\\\\?\\" + value
    with open(value, "rb") as stream:
        return stream.read()


def digest(raw: bytes) -> str:
    return hashlib.sha256(raw).hexdigest()


def key(path: str) -> str:
    return str(Path(path).resolve()).casefold()


def project_from_obj(path: str) -> str | None:
    parts = PureWindowsPath(path).parts
    for index, part in enumerate(parts[:-1]):
        if part.casefold() == "obj":
            return parts[index + 1].casefold()
    return None


def rewrite(value, path_map):
    if isinstance(value, dict):
        return {name: rewrite(item, path_map) for name, item in value.items()}
    if isinstance(value, list):
        return [rewrite(item, path_map) for item in value]
    if isinstance(value, str) and (len(value) > 2 and value[1:3] == ":\\"):
        return path_map.get(key(value), value)
    return value


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--release-inventory", type=Path, required=True)
    parser.add_argument("--studio-inventory", type=Path, required=True)
    parser.add_argument("--prior-capture", type=Path, required=True)
    parser.add_argument("--new-generator-manifest", type=Path, required=True)
    parser.add_argument("--new-generated-root", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--receipt", type=Path, required=True)
    args = parser.parse_args()
    if args.output.exists() or args.receipt.exists():
        raise SystemExit("refusing to overwrite normalized inventory or receipt")

    release_raw = read_bytes(args.release_inventory)
    release = json.loads(release_raw)
    studio = json.loads(read_bytes(args.studio_inventory))
    prior = json.loads(read_bytes(args.prior_capture))
    manifest = json.loads(read_bytes(args.new_generator_manifest))
    if release.get("configuration") != "Release" or studio.get("configuration") != "Release":
        raise SystemExit("both inventories must describe Release")
    if manifest.get("status") != "PASS_HASHED_EMITTED_GENERATOR_FILES":
        raise SystemExit("new generated-source manifest is not qualified")

    path_map: dict[str, str] = {}
    map_rows = []
    prior_generated = {item["hintName"]: item for item in prior.get("generatedSources", [])}
    new_generated = {item["hintName"]: item for item in manifest.get("files", [])}
    if len(prior_generated) != 50 or len(new_generated) != 50 or set(prior_generated) != set(new_generated):
        raise SystemExit("prior and current generator hint-name sets differ")

    for hint, current in new_generated.items():
        previous = prior_generated[hint]
        identity = (current["generator"], current["sha256"], current["bytes"])
        prior_identity = (previous["generator"], previous["sha256"], previous["length"])
        if identity != prior_identity:
            raise SystemExit(f"generator identity/bytes differ: {hint}")
        current_path = args.new_generated_root.joinpath(*PurePosixPath(current["path"]).parts)
        previous_path = Path(previous["path"])
        if digest(read_bytes(current_path)) != current["sha256"] or digest(read_bytes(previous_path)) != previous["sha256"]:
            raise SystemExit(f"generated output bytes are stale: {hint}")
        path_map[key(str(current_path))] = str(previous_path.resolve())
        map_rows.append({"kind": "generator-output", "generator": current["generator"], "hintName": hint,
                         "sha256": current["sha256"], "byteLength": current["bytes"],
                         "currentPath": str(current_path.resolve()), "priorCapturedPath": str(previous_path.resolve())})

    studio_sources = studio.get("capturedSourceFiles", [])
    if not studio_sources:
        raise SystemExit("Studio inventory has no captured source file records")
    for item in release.get("files", []):
        current_path = str(Path(item["path"]).resolve())
        if key(current_path) in path_map:
            continue
        if project_from_obj(current_path) is None:
            continue
        basename = Path(current_path).name.casefold()
        project = project_from_obj(current_path)
        candidates = [row for row in studio_sources
                      if row.get("sha256") == item["sha256"] and row.get("length") == item["length"]
                      and Path(row["path"]).name.casefold() == basename
                      and project_from_obj(row["path"]) == project]
        if len(candidates) == 1:
            previous_path = str(Path(candidates[0]["path"]).resolve())
            if digest(read_bytes(previous_path)) != item["sha256"]:
                raise SystemExit(f"prior SDK obj source bytes differ: {current_path}")
            path_map[key(current_path)] = previous_path
            map_rows.append({"kind": "sdk-generated-csc-source", "project": project, "basename": basename,
                             "sha256": item["sha256"], "byteLength": item["length"],
                             "currentPath": current_path, "priorCapturedPath": previous_path})

    normalized = rewrite(release, path_map)
    output_raw = (json.dumps(normalized, indent=2, ensure_ascii=False) + "\n").encode("utf-8")
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_bytes(output_raw)
    receipt = {
        "schema": "circuitweave.release-inventory-capture-root-normalization/v1",
        "status": "PASS_GENERATOR_AND_SDK_OUTPUT_ROOTS_NORMALIZED_TO_EXISTING_CAPTURE",
        "releaseInventorySha256": digest(release_raw),
        "normalizedInventorySha256": digest(output_raw),
        "priorCaptureSha256": digest(read_bytes(args.prior_capture)),
        "newGeneratorManifestSha256": digest(read_bytes(args.new_generator_manifest)),
        "generatorOutputs": len(new_generated),
        "normalizedPathCount": len(path_map),
        "mappingRule": "Only generated-output and SDK obj file paths were remapped after matching generator/project identity, basename, SHA-256 and length. Semantic fields and byte identities were not changed.",
        "mappings": map_rows,
    }
    args.receipt.parent.mkdir(parents=True, exist_ok=True)
    args.receipt.write_text(json.dumps(receipt, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(json.dumps({"status": receipt["status"], "generatorOutputs": len(new_generated),
                      "normalizedPathCount": len(path_map), "normalizedInventorySha256": digest(output_raw)}))


if __name__ == "__main__":
    main()
