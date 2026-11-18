"""Verify configuration-specific source symbol sets and TESTING guards."""
import argparse
import hashlib
import json
import pathlib


def digest(path: pathlib.Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def active_conditions(source: pathlib.Path, line_number: int) -> list[str]:
    stack: list[str] = []
    for raw in source.read_text(encoding="utf-8-sig").splitlines()[:line_number - 1]:
        directive = raw.strip()
        if directive.startswith("#if "):
            stack.append(directive[4:].strip())
        elif directive.startswith("#elif "):
            if stack:
                stack[-1] = "elif " + directive[6:].strip()
        elif directive == "#else":
            if stack:
                stack[-1] = "else"
        elif directive == "#endif" and stack:
            stack.pop()
    return stack


def load_replay(path: pathlib.Path, expected_config: str) -> dict:
    replay = json.loads(path.read_text(encoding="utf-8"))
    root = replay["rootObservation"]
    complete = root["completeness"]
    if not complete["complete"] or complete["missing"] or complete["unexpected"] or complete["declarationMismatches"]:
        raise SystemExit(f"{expected_config} replay inventory is incomplete")
    if root["diagnostics"] or any(project["diagnostics"] for project in replay["projects"]):
        raise SystemExit(f"{expected_config} replay has diagnostics")
    return replay


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--debug-replay", required=True, type=pathlib.Path)
    parser.add_argument("--release-replay", required=True, type=pathlib.Path)
    parser.add_argument("--output", required=True, type=pathlib.Path)
    args = parser.parse_args()

    debug = load_replay(args.debug_replay, "Debug")
    release = load_replay(args.release_replay, "Release")
    droot = debug["rootObservation"]
    rroot = release["rootObservation"]
    if droot["project"] != rroot["project"]:
        raise SystemExit("Debug and Release roots differ")

    dtypes = {item["symbol"]: item for item in droot["types"]}
    rtypes = {item["symbol"]: item for item in rroot["types"]}
    if len(dtypes) != len(droot["types"]) or len(rtypes) != len(rroot["types"]):
        raise SystemExit("duplicate symbol IDs in a replay")
    debug_only = sorted(dtypes.keys() - rtypes.keys())
    release_only = sorted(rtypes.keys() - dtypes.keys())
    if release_only:
        raise SystemExit(f"unexpected Release-only source types: {release_only[:10]}")

    checked: dict[str, dict] = {}
    for symbol in debug_only:
        declaration_checks = []
        for declaration in dtypes[symbol]["declarations"]:
            source = pathlib.Path(declaration["path"])
            provenance = declaration.get("provenance", {})
            expected_sha = provenance.get("sourceSha256")
            if not expected_sha or digest(source) != expected_sha:
                raise SystemExit(f"source bytes differ from replay provenance: {source}")
            conditions = active_conditions(source, declaration["line"])
            if not any("TESTING" in condition for condition in conditions):
                raise SystemExit(f"Debug-only type is not guarded by TESTING: {symbol} at {source}:{declaration['line']}")
            declaration_checks.append({"path": str(source), "line": declaration["line"],
                                       "sourceSha256": expected_sha, "activeConditions": conditions})
        checked[symbol] = {"kind": dtypes[symbol]["kind"], "declarations": declaration_checks}

    if len(dtypes) != 3202 or len(rtypes) != 3183 or len(debug_only) != 19:
        raise SystemExit("configuration-specific inventory counts differ from observed captures")
    if droot["completeness"]["observedDeclarationCount"] != 3617 or rroot["completeness"]["observedDeclarationCount"] != 3592:
        raise SystemExit("configuration-specific declaration counts differ from observed captures")

    receipt = {
        "schema": "circuitweave.debug-release-replay-symbol-set-check/v1",
        "status": "PASS_CONFIGURATION_SPECIFIC_SYMBOL_INVENTORY_AND_TESTING_GUARDS",
        "rootProject": droot["project"],
        "debugReplaySha256": digest(args.debug_replay),
        "releaseReplaySha256": digest(args.release_replay),
        "debug": {"types": len(dtypes), "declarations": droot["completeness"]["observedDeclarationCount"],
                  "defines": "TRACE;TESTING;DEBUG"},
        "release": {"types": len(rtypes), "declarations": rroot["completeness"]["observedDeclarationCount"],
                    "defines": "TRACE;RELEASE"},
        "debugOnlyTypeCount": len(debug_only),
        "releaseOnlyTypeCount": len(release_only),
        "debugOnlyTypes": checked,
        "limitations": [
            "Confirms inventory set differences and source #if TESTING guards using captured dirty Model bytes.",
            "Does not prove compiler-equivalent replay, binary/API equivalence, generator execution, or hardware elaboration.",
        ],
    }
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(receipt, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"status": receipt["status"], "debugOnlyTypes": len(debug_only),
                      "receiptSha256": digest(args.output)}, ensure_ascii=False))


if __name__ == "__main__":
    main()
