#!/usr/bin/env python3
"""Attach exact captured MSBuild generated-source file provenance to Roslyn inventory."""
import argparse
import hashlib
import json
from pathlib import Path


def sha(raw: bytes) -> str:
    return hashlib.sha256(raw).hexdigest()


def read(path: Path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def read_bytes(path: Path) -> bytes:
    value = str(path.resolve())
    if len(value) >= 248 and not value.startswith("\\\\?\\"):
        value = "\\\\?\\" + value
    with open(value, "rb") as stream:
        return stream.read()


def main() -> None:
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--inventory", type=Path, required=True)
    ap.add_argument("--capture", type=Path, required=True)
    ap.add_argument("--generator-manifest", type=Path, required=True)
    ap.add_argument("--output", type=Path, required=True)
    ap.add_argument("--receipt", type=Path, required=True)
    args = ap.parse_args()
    if args.output.exists() or args.receipt.exists():
        raise SystemExit("refusing to overwrite an existing output or receipt")

    inventory_raw = args.inventory.read_bytes()
    capture_raw = args.capture.read_bytes()
    manifest_raw = read_bytes(args.generator_manifest)
    inventory = json.loads(inventory_raw)
    capture = json.loads(capture_raw)
    manifest = json.loads(manifest_raw)
    if inventory.get("schema") != "hardwarebridge.semantic-inventory/v1":
        raise SystemExit("unexpected semantic inventory schema")
    if inventory.get("configuration") != "Release":
        raise SystemExit("this enrichment is scoped to a Release inventory")
    if inventory.get("sourceInventorySha256") != sha(capture_raw):
        raise SystemExit("inventory/capture identity mismatch")
    if manifest.get("fileCount") != 50 or len(capture.get("generatedSources", [])) != 50:
        raise SystemExit("expected exactly 50 captured generated-source outputs")

    captured = {str(Path(row["path"]).resolve()).casefold(): row
                for row in capture["generatedSources"]}
    generated_root = args.generator_manifest.resolve().parent / "generated"
    manifested = {str((generated_root / row["path"]).resolve()).casefold(): row
                  for row in manifest["files"]}
    if len(captured) != 50 or set(captured) != set(manifested):
        raise SystemExit("generated capture and MSBuild manifest path sets differ")
    for key, row in captured.items():
        manifest_row = manifested[key]
        path = Path(row["path"])
        raw = read_bytes(path)
        if (row["sha256"] != manifest_row["sha256"] or
                row["length"] != manifest_row["bytes"] or
                sha(raw) != row["sha256"] or len(raw) != row["length"]):
            raise SystemExit(f"generated file bytes differ from the capture/manifest: {path}")

    generated_declarations = {}
    for type_row in inventory["types"]:
        for declaration in type_row["declarations"]:
            provenance = declaration["provenance"]
            if provenance.get("origin") == "generated-source-text":
                key = str(Path(declaration["location"]["file"]).resolve()).casefold()
                if key not in captured:
                    raise SystemExit("Roslyn generated declaration has no captured MSBuild file")
                row = captured[key]
                if provenance.get("textUtf8Sha256") is None:
                    raise SystemExit("generated declaration lacks its Roslyn text digest")
                if sha(read_bytes(Path(row["path"])).decode("utf-8-sig").encode("utf-8")) != provenance["textUtf8Sha256"]:
                    raise SystemExit("Roslyn generated text digest differs from captured file text")
                provenance["capturedMsbuildOutput"] = {
                    "path": row["path"], "sha256": row["sha256"],
                    "byteLength": row["length"], "generator": row["generator"],
                    "hintName": row["hintName"],
                }
                generated_declarations[key] = row
    if set(generated_declarations) != set(captured):
        absent = sorted(set(captured) - set(generated_declarations))
        raise SystemExit(f"captured generated sources absent from Roslyn declarations: {absent[:3]}")

    inventory["capturedMsbuildGeneratedOutputs"] = {
        "status": "BYTE_CAPTURED_FROM_EVALUATED_RELEASE_CSC_CLOSURE_GENERATOR_NOT_RERUN_IN_REPLAY",
        "manifestSha256": sha(manifest_raw),
        "files": [{"path": row["path"], "sha256": row["sha256"],
                   "byteLength": row["length"], "generator": row["generator"],
                   "hintName": row["hintName"]}
                  for row in sorted(captured.values(), key=lambda x: x["path"].casefold())],
    }
    inventory["inventoryScope"] = {
        "status": "COMPLETE_WITHIN_CAPTURED_RELEASE_CSC_CLOSURE_INDEPENDENT_ROSLYN_REPLAY",
        "typeCount": len(inventory["types"]),
        "declarationCount": sum(len(x["declarations"]) for x in inventory["types"]),
        "limitation": "This does not reproduce the original MSBuild Csc compiler switches, analyzer config, or generator execution; it binds replayed generated declarations to the exact generated output bytes captured from the evaluated Release closure.",
    }
    output_raw = (json.dumps(inventory, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.receipt.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_bytes(output_raw)
    receipt = {
        "schema": "circuitweave.release-inventory-generated-provenance-check/v1",
        "status": "PASS_ALL_50_GENERATED_DECLARATIONS_BOUND_TO_CAPTURED_MSBUILD_OUTPUT_BYTES",
        "configuration": "Release", "generatedOutputCount": len(captured),
        "generatedDeclarationFileCount": len(generated_declarations),
        "sourceDeclarations": sum(1 for t in inventory["types"] for d in t["declarations"]
                                   if d["provenance"].get("origin") == "captured-source-bytes"),
        "totalTypes": len(inventory["types"]),
        "totalDeclarations": sum(len(x["declarations"]) for x in inventory["types"]),
        "inventoryInputSha256": sha(inventory_raw), "captureSha256": sha(capture_raw),
        "generatorManifestSha256": sha(manifest_raw), "outputSha256": sha(output_raw),
        "outputByteLength": len(output_raw),
        "scope": "Exact captured generated output bytes are mapped to Roslyn declaration text hashes and generator/hint names; generator execution was not repeated and the inventory remains unqualified beyond its captured Release Csc closure.",
    }
    args.receipt.write_text(json.dumps(receipt, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"status": receipt["status"], "generatedFiles": len(captured),
                      "types": receipt["totalTypes"], "declarations": receipt["totalDeclarations"],
                      "outputSha256": receipt["outputSha256"]}))


if __name__ == "__main__":
    main()
