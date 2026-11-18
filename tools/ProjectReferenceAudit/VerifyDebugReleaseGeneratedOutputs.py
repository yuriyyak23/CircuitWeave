"""Independently verify generated source bytes in archived Debug/Release Csc captures."""
import argparse
import hashlib
import json
import os
import pathlib


def sha(path: pathlib.Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def read_bytes(path: pathlib.Path) -> bytes:
    value = extended_path(path)
    with open(value, "rb") as stream:
        return stream.read()


def extended_path(path: pathlib.Path) -> str:
    value = os.path.abspath(os.fspath(path))
    if os.name == "nt" and len(value) >= 248 and not value.startswith("\\\\?\\"):
        value = "\\\\?\\" + value
    return value


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--debug-bundle", required=True, type=pathlib.Path)
    parser.add_argument("--release-bundle", required=True, type=pathlib.Path)
    parser.add_argument("--crosscheck", required=True, type=pathlib.Path)
    parser.add_argument("--output", required=True, type=pathlib.Path)
    args = parser.parse_args()

    bundles = {"debug": args.debug_bundle.resolve(), "release": args.release_bundle.resolve()}
    manifests = {}
    records = {}
    for configuration, bundle in bundles.items():
        manifest_path = bundle / "generator-output-manifest.json"
        manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
        if manifest.get("schema") != "circuitweave.msbuild-generator-output-manifest/v1":
            raise SystemExit(f"unsupported manifest schema: {manifest_path}")
        if manifest.get("status") != "PASS_HASHED_EMITTED_GENERATOR_FILES":
            raise SystemExit(f"generator capture is not complete: {manifest_path}")
        rows = {}
        for row in manifest["files"]:
            key = (row["project"], row["generator"], row["hintName"], row["path"])
            if key in rows:
                raise SystemExit(f"duplicate generated output key in {configuration}: {key}")
            generated = bundle / "generated" / pathlib.PurePosixPath(row["path"])
            if not os.path.isfile(extended_path(generated)):
                raise SystemExit(f"missing archived generated source: {generated}")
            payload = read_bytes(generated)
            digest = hashlib.sha256(payload).hexdigest()
            if len(payload) != row["bytes"] or digest != row["sha256"]:
                raise SystemExit(f"archived generated source differs from manifest: {generated}")
            rows[key] = {"bytes": len(payload), "sha256": digest}
        if len(rows) != manifest.get("fileCount"):
            raise SystemExit(f"manifest fileCount mismatch: {configuration}")
        manifests[configuration] = {
            "path": str(manifest_path),
            "sha256": sha(manifest_path),
            "fileCount": len(rows),
            "fileSetSha256": manifest["fileSetSha256"],
            "archiveVerified": True,
        }
        records[configuration] = rows

    if records["debug"] != records["release"]:
        only_debug = sorted(set(records["debug"]) - set(records["release"]))
        only_release = sorted(set(records["release"]) - set(records["debug"]))
        changed = sorted(k for k in set(records["debug"]) & set(records["release"])
                         if records["debug"][k] != records["release"][k])
        raise SystemExit(json.dumps({"onlyDebug": only_debug, "onlyRelease": only_release, "changed": changed}))

    crosscheck = json.loads(args.crosscheck.read_text(encoding="utf-8"))
    if crosscheck.get("schema") != "circuitweave.hybridcpu-debug-release-csc-crosscheck/v1":
        raise SystemExit("unsupported Debug/Release crosscheck schema")
    if crosscheck["builds"]["debug"]["cscTasks"] != 6 or crosscheck["builds"]["release"]["cscTasks"] != 6:
        raise SystemExit("crosscheck does not describe six Csc tasks per configuration")
    if manifests["debug"]["fileCount"] != 50 or manifests["release"]["fileCount"] != 50:
        raise SystemExit("expected 50 generated source outputs per configuration")

    receipt = {
        "schema": "circuitweave.debug-release-generated-source-independent-check/v1",
        "status": "PASS_ARCHIVED_GENERATED_SOURCE_BYTE_IDENTITY",
        "modelCommit": crosscheck["modelCommit"],
        "goldenCommit": crosscheck["goldenCommit"],
        "crosscheckSha256": sha(args.crosscheck),
        "manifests": manifests,
        "generatedOutputs": {"debug": len(records["debug"]), "release": len(records["release"]),
                              "sameKeysBytesAndSha256": True},
        "limitations": [
            "Verifies archived generated output files against both manifests and compares exact path/hint/byte/hash identities.",
            "Does not prove compiler-equivalent Roslyn replay or explain the MSBuild EmbeddedFiles parameter semantics.",
            "Builds and source bytes are from the captured dirty Model worktree, not the pinned Golden commit.",
        ],
    }
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(receipt, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"status": receipt["status"], "generatedOutputs": 50,
                      "receiptSha256": sha(args.output)}, ensure_ascii=False))


if __name__ == "__main__":
    main()
