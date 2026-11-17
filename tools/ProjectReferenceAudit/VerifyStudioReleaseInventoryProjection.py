#!/usr/bin/env python3
"""Check that a Studio source inventory matches the captured Release Roslyn projection."""
import argparse
import hashlib
import json
from pathlib import Path


def sha_path(path: Path) -> str:
    h = hashlib.sha256()
    value = str(path.resolve())
    if len(value) >= 248 and not value.startswith("\\\\?\\"):
        value = "\\\\?\\" + value
    with open(value, "rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(block)
    return h.hexdigest()


def file_sha(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def declarations(rows):
    return sorted((
        str(row["location"]["file"]).casefold(),
        row["location"]["startLine"], row["location"]["startColumn"],
        row["location"]["endLine"], row["location"]["endColumn"],
        tuple(sorted(row.get("memberIds", []))),
        tuple(sorted(row.get("attributes", []))),
        tuple(sorted(row.get("modifiers", []))),
        row.get("provenance", {}).get("origin"),
    ) for row in rows)


def main() -> None:
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--release-inventory", type=Path, required=True)
    ap.add_argument("--studio-inventory", type=Path, required=True)
    ap.add_argument("--output", type=Path, required=True)
    args = ap.parse_args()
    if args.output.exists():
        raise SystemExit("refusing to overwrite receipt")
    release_raw = args.release_inventory.read_bytes()
    studio_raw = args.studio_inventory.read_bytes()
    release = json.loads(release_raw)
    studio = json.loads(studio_raw)
    if release.get("configuration") != "Release" or studio.get("configuration") != "Release":
        raise SystemExit("both inventories must describe Release")
    release_types = {row["symbol"]: row for row in release["types"]}
    studio_types = {row["symbol"]: row for row in studio["symbols"]}
    if len(release_types) != len(release["types"]) or len(studio_types) != len(studio["symbols"]):
        raise SystemExit("duplicate type symbols")
    if set(release_types) != set(studio_types):
        raise SystemExit("type symbol sets differ")
    release_sources = {str(Path(row["path"]).resolve()).casefold(): row for row in release["files"]}
    studio_sources = {str(Path(row["path"]).resolve()).casefold(): row for row in studio["capturedSourceFiles"]}
    generated_files = {str(Path(row["path"]).resolve()).casefold(): row
                       for row in release["capturedMsbuildGeneratedOutputs"]["files"]}
    fields = ("assembly", "kind", "namespace", "metadataName", "accessibility", "attributes", "dependencies")
    for symbol, r in release_types.items():
        s = studio_types[symbol]
        for field in fields:
            if r.get(field) != s.get(field):
                raise SystemExit(f"{field} mismatch: {symbol}")
        release_members = {m["id"]: m for m in r["members"]}
        studio_members = {m["id"]: m for m in s["members"]}
        if set(release_members) != set(studio_members):
            raise SystemExit(f"member identity mismatch: {symbol}")
        for member_id, rm in release_members.items():
            sm = studio_members[member_id]
            for field in ("symbol", "kind", "accessibility", "isStatic", "attributes", "locations"):
                if rm.get(field) != sm.get(field):
                    raise SystemExit(f"member {field} mismatch: {member_id}")
            if len(rm.get("dependencies", [])) != sm.get("observedDependencyCount"):
                raise SystemExit(f"member dependency count mismatch: {member_id}")
        if declarations(r["declarations"]) != declarations(s["declarations"]):
            raise SystemExit(f"declaration coordinates/member ownership mismatch: {symbol}")
        for declaration in r["declarations"]:
            provenance = declaration.get("provenance", {})
            path_key = str(Path(declaration["location"]["file"]).resolve()).casefold()
            if provenance.get("origin") == "captured-source-bytes":
                source_row = studio_sources.get(path_key)
                if (source_row is None or source_row.get("sha256") != provenance.get("sourceSha256") or
                        Path(provenance.get("project", "")).stem != source_row.get("project")):
                    raise SystemExit(f"source declaration file provenance mismatch: {symbol}")
            elif provenance.get("origin") == "generated-source-text" and path_key not in generated_files:
                raise SystemExit(f"generated declaration path not in captured output manifest: {symbol}")
    if len(release_sources) != len(release["files"]) or not set(release_sources).issubset(studio_sources):
        raise SystemExit("Release Csc root source set is not contained in Studio captured sources")
    for key, row in release_sources.items():
        other = studio_sources[key]
        if (row["sha256"], row["length"]) != (other["sha256"], other["length"]):
            raise SystemExit(f"captured source byte identity mismatch: {row['path']}")
        if sha_path(Path(row["path"])) != row["sha256"]:
            raise SystemExit(f"current source bytes stale: {row['path']}")
    release_generated = {(row["generator"], row["hintName"], row["sha256"], row["byteLength"])
                        for row in release["capturedMsbuildGeneratedOutputs"]["files"]}
    studio_generated = {(row["generator"], row["hintName"], row["sha256"], row["length"])
                       for row in studio["generatedSourceFiles"]}
    if release_generated != studio_generated:
        raise SystemExit("generated source identities differ")
    result = {
        "schema": "circuitweave.studio-release-inventory-projection-check/v1",
        "status": "PASS_STUDIO_INVENTORY_EQUALS_CAPTURED_RELEASE_ROSLYN_PROJECTION",
        "configuration": "Release", "typesCompared": len(release_types),
        "declarationsCompared": sum(len(row["declarations"]) for row in release_types.values()),
        "membersCompared": sum(len(row["members"]) for row in release_types.values()),
        "rootCscSourcesCompared": len(release_sources),
        "studioCapturedSources": len(studio_sources),
        "generatedOutputsCompared": len(release_generated),
        "releaseInventorySha256": file_sha(args.release_inventory),
        "studioInventorySha256": file_sha(args.studio_inventory),
        "scope": "Exact Release type/member semantic fields and attributes, member dependency counts/coordinates, declaration coordinates/member ownership/modifiers/provenance, root source byte identities and generated-output identities compared. Studio role assignments and source-to-HWIR map completeness are outside this check.",
    }
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(result))


if __name__ == "__main__":
    main()
