#!/usr/bin/env python3
"""Read-only byte and non-promotion verifier for a qualification-preflight index."""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import sys
import tempfile
from pathlib import Path
from typing import Any


SCHEMA = "circuitweave.qualification-preflight-evidence-index/v1"
HEX_SHA256 = re.compile(r"^[0-9a-fA-F]{64}$")


class VerificationError(Exception):
    def __init__(self, code: str, message: str, **details: Any) -> None:
        super().__init__(message)
        self.code = code
        self.details = details


def sha256(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def file_pin(path: Path) -> tuple[int, str]:
    """Hash a file in bounded memory, returning its exact byte length and SHA-256."""
    digest = hashlib.sha256()
    byte_length = 0
    with path.open("rb") as stream:
        while chunk := stream.read(1024 * 1024):
            byte_length += len(chunk)
            digest.update(chunk)
    return byte_length, digest.hexdigest()


def is_within(path: Path, root: Path) -> bool:
    """Case-aware containment using the host platform's path rules."""
    try:
        common = os.path.commonpath((os.fspath(path), os.fspath(root)))
    except ValueError:
        return False
    return os.path.normcase(common) == os.path.normcase(os.fspath(root))


def _resolved_directory(value: Path, name: str) -> Path:
    try:
        result = value.resolve(strict=True)
    except OSError as exc:
        raise VerificationError("MISSING_ROOT", f"{name} does not resolve to an existing directory: {value}") from exc
    if not result.is_dir():
        raise VerificationError("INVALID_ROOT", f"{name} is not a directory: {result}")
    return result


def _refuses_promotion(index: dict[str, Any]) -> None:
    if index.get("schema") != SCHEMA:
        raise VerificationError("SCHEMA_MISMATCH", "Unexpected evidence-index schema.",
                                observed=index.get("schema"))
    if index.get("status") != "PreQualificationOnly":
        raise VerificationError("TOP_STATUS_PROMOTED", "Index status must remain PreQualificationOnly.",
                                observed=index.get("status"))
    if index.get("qualificationAccepted") is not False:
        raise VerificationError("QUALIFICATION_PROMOTED", "qualificationAccepted must remain false.")
    if index.get("admission") != "None":
        raise VerificationError("ADMISSION_PROMOTED", "admission must remain None.",
                                observed=index.get("admission"))
    if index.get("signingPerformed") is not False:
        raise VerificationError("SIGNING_FLAG_PROMOTED", "signingPerformed must remain false.")

    readiness = index.get("readiness")
    if not isinstance(readiness, dict):
        raise VerificationError("READINESS_MISSING", "readiness must be an object.")
    expected_readiness = {"M0-Q": "Blocked", "M6-Q": "NotRun", "M8-Q": "NotRun",
                          "overall": "NotEstablished"}
    for key, expected in expected_readiness.items():
        if readiness.get(key) != expected:
            raise VerificationError("READINESS_PROMOTED", f"Unexpected readiness value for {key}.",
                                    field=key, expected=expected, observed=readiness.get(key))

    evidence = index.get("evidence")
    if not isinstance(evidence, list) or not evidence:
        raise VerificationError("EVIDENCE_MISSING", "evidence must be a nonempty array.")
    seen_ids: set[str] = set()
    for entry_number, entry in enumerate(evidence):
        if not isinstance(entry, dict):
            raise VerificationError("EVIDENCE_ENTRY_INVALID", "Evidence entry must be an object.",
                                    entry=entry_number)
        entry_id = entry.get("id")
        if not isinstance(entry_id, str) or not entry_id.strip() or entry_id in seen_ids:
            raise VerificationError("EVIDENCE_ID_INVALID", "Evidence IDs must be unique nonempty strings.",
                                    entry=entry_number, observed=entry_id)
        seen_ids.add(entry_id)
        status = entry.get("status")
        if not isinstance(status, str) or not status.strip():
            raise VerificationError("EVIDENCE_STATUS_MISSING", "Every evidence item needs a status.", id=entry_id)
        # Normalize punctuation so both NotAdmitted and Not-Admitted are treated
        # as explicit non-promotion statuses before checking positive terms.
        lowered = re.sub(r"[^a-z0-9]", "", status.casefold())
        for negative in ("notadmitted", "notqualified", "notaccepted", "unqualified"):
            lowered = lowered.replace(negative, "")
        if any(promoted in lowered for promoted in ("admitted", "qualified", "accepted")):
            raise VerificationError("EVIDENCE_STATUS_PROMOTED", "Evidence status implies promotion.",
                                    id=entry_id, observed=status)


def verify_index(index_path: Path, core_root: Path, allowed_roots: list[Path]) -> dict[str, Any]:
    core = _resolved_directory(core_root, "CoreRoot")
    roots = [core]
    roots.extend(_resolved_directory(root, "AllowedRoot") for root in allowed_roots)
    normalized_roots: list[Path] = []
    for root in roots:
        if not any(os.path.normcase(os.fspath(root)) == os.path.normcase(os.fspath(existing))
                   for existing in normalized_roots):
            normalized_roots.append(root)

    try:
        resolved_index = index_path.resolve(strict=True)
    except OSError as exc:
        raise VerificationError("INDEX_MISSING", f"Index file does not exist: {index_path}") from exc
    if not is_within(resolved_index, core):
        raise VerificationError("INDEX_PATH_ESCAPE", "IndexPath must be contained by CoreRoot.",
                                path=str(resolved_index), coreRoot=str(core))
    try:
        index_bytes = resolved_index.read_bytes()
        index = json.loads(index_bytes)
    except (OSError, UnicodeDecodeError, json.JSONDecodeError) as exc:
        raise VerificationError("INDEX_INVALID", f"Could not read valid JSON index: {resolved_index}") from exc
    if not isinstance(index, dict):
        raise VerificationError("INDEX_INVALID", "Evidence index root must be a JSON object.")

    _refuses_promotion(index)
    checked: list[dict[str, Any]] = []
    for entry in index["evidence"]:
        artifacts = entry.get("artifacts")
        if not isinstance(artifacts, list) or not artifacts:
            raise VerificationError("ARTIFACTS_MISSING", "Each evidence item must declare artifacts.",
                                    id=entry["id"])
        for artifact_number, artifact in enumerate(artifacts):
            if not isinstance(artifact, dict):
                raise VerificationError("ARTIFACT_INVALID", "Artifact pin must be an object.",
                                        id=entry["id"], artifact=artifact_number)
            artifact_path = artifact.get("path")
            byte_length = artifact.get("byteLength")
            digest = artifact.get("sha256")
            if not isinstance(artifact_path, str) or not artifact_path.strip():
                raise VerificationError("ARTIFACT_PATH_INVALID", "Artifact path must be a nonempty string.",
                                        id=entry["id"], artifact=artifact_number)
            if isinstance(byte_length, bool) or not isinstance(byte_length, int) or byte_length < 0:
                raise VerificationError("ARTIFACT_LENGTH_INVALID", "Artifact byteLength must be a nonnegative integer.",
                                        id=entry["id"], path=artifact_path)
            if not isinstance(digest, str) or not HEX_SHA256.fullmatch(digest):
                raise VerificationError("ARTIFACT_SHA_INVALID", "Artifact sha256 must be 64 hexadecimal digits.",
                                        id=entry["id"], path=artifact_path)

            declared = Path(artifact_path)
            candidate = declared if declared.is_absolute() else core / declared
            try:
                resolved = candidate.resolve(strict=True)
            except OSError as exc:
                raise VerificationError("ARTIFACT_MISSING", f"Pinned artifact is missing: {artifact_path}",
                                        id=entry["id"], path=artifact_path) from exc
            if not any(is_within(resolved, root) for root in normalized_roots):
                raise VerificationError("ARTIFACT_PATH_ESCAPE", "Artifact resolves outside all explicitly allowed roots.",
                                        id=entry["id"], path=artifact_path, resolved=str(resolved))
            if not resolved.is_file():
                raise VerificationError("ARTIFACT_NOT_FILE", f"Pinned artifact is not a regular file: {resolved}",
                                        id=entry["id"], path=artifact_path)
            try:
                actual_length, actual_sha = file_pin(resolved)
            except OSError as exc:
                raise VerificationError("ARTIFACT_READ_FAILED", f"Could not read pinned artifact: {resolved}",
                                        id=entry["id"], path=artifact_path) from exc
            if actual_length != byte_length or actual_sha.casefold() != digest.casefold():
                raise VerificationError("ARTIFACT_PIN_MISMATCH", "Artifact bytes do not match declared length/SHA-256.",
                                        id=entry["id"], path=artifact_path,
                                        expectedByteLength=byte_length, actualByteLength=actual_length,
                                        expectedSha256=digest, actualSha256=actual_sha)
            checked.append({"id": entry["id"], "path": artifact_path,
                            "byteLength": actual_length, "sha256": actual_sha})

    return {
        "schema": "circuitweave.qualification-preflight-index-verification/v1",
        "status": "PASS_PREQUALIFICATION_INDEX_PINS_AND_STATUS",
        "indexPath": str(resolved_index),
        "indexByteLength": len(index_bytes),
        "indexSha256": sha256(index_bytes),
        "coreRoot": str(core),
        "allowedRoots": [str(root) for root in normalized_roots],
        "evidenceCount": len(index["evidence"]),
        "artifactCount": len(checked),
        "artifactPinMismatches": 0,
        "qualificationAccepted": False,
        "admission": "None",
        "signingPerformed": False,
        "readiness": index["readiness"],
        "artifacts": checked,
        "scope": "Read-only prequalification custody check; not admission, signature, acceptance, or qualification.",
    }


def self_test() -> dict[str, Any]:
    checks = 0

    def expect_failure(code: str, action) -> None:
        nonlocal checks
        try:
            action()
        except VerificationError as exc:
            if exc.code != code:
                raise AssertionError(f"Expected {code}, got {exc.code}: {exc}") from exc
            checks += 1
            return
        raise AssertionError(f"Expected verifier refusal {code}.")

    with tempfile.TemporaryDirectory(prefix="cw-qualification-index-") as temp:
        root = Path(temp).resolve()
        core = root / "core"
        studio = root / "studio"
        core.mkdir()
        studio.mkdir()
        relative = core / "one.bin"
        external = studio / "two.bin"
        relative.write_bytes(b"core-pin")
        external.write_bytes(b"studio-pin")
        index_path = core / "index.json"
        index = {
            "schema": SCHEMA,
            "status": "PreQualificationOnly",
            "qualificationAccepted": False,
            "admission": "None",
            "signingPerformed": False,
            "readiness": {"M0-Q": "Blocked", "M6-Q": "NotRun", "M8-Q": "NotRun",
                          "overall": "NotEstablished"},
            "evidence": [{"id": "relative", "status": "DiagnosticOnly/NotAdmitted",
                          "artifacts": [{"path": "one.bin", "byteLength": 8,
                                         "sha256": sha256(relative.read_bytes())}]},
                         {"id": "external", "status": "SyntheticOnly/StructuralOnly",
                          "artifacts": [{"path": str(external), "byteLength": 10,
                                         "sha256": sha256(external.read_bytes())}]}],
        }

        def write_index(value: dict[str, Any]) -> None:
            index_path.write_text(json.dumps(value), encoding="utf-8")

        write_index(index)
        valid = verify_index(index_path, core, [studio])
        assert valid["artifactCount"] == 2 and valid["artifactPinMismatches"] == 0
        checks += 1

        hyphenated_negative = json.loads(json.dumps(index))
        hyphenated_negative["evidence"][0]["status"] = "DiagnosticOnly/Not-Admitted"
        write_index(hyphenated_negative)
        valid = verify_index(index_path, core, [studio])
        assert valid["artifactCount"] == 2
        checks += 1

        missing_index = json.loads(json.dumps(index))
        missing_index["evidence"][0]["artifacts"][0]["path"] = "missing.bin"
        write_index(missing_index)
        expect_failure("ARTIFACT_MISSING", lambda: verify_index(index_path, core, [studio]))

        escaped_index = json.loads(json.dumps(index))
        escaped_index["evidence"][0]["artifacts"][0]["path"] = str(root / "outside.bin")
        (root / "outside.bin").write_bytes(b"outside!")
        escaped_index["evidence"][0]["artifacts"][0]["byteLength"] = 8
        escaped_index["evidence"][0]["artifacts"][0]["sha256"] = sha256(b"outside!")
        write_index(escaped_index)
        expect_failure("ARTIFACT_PATH_ESCAPE", lambda: verify_index(index_path, core, [studio]))

        symlink_case = "symlink-escape:SKIPPED (symlink creation unavailable)"
        link = core / "outside-link.bin"
        try:
            os.symlink(str(root / "outside.bin"), str(link))
        except (NotImplementedError, OSError):
            pass
        else:
            symlink_index = json.loads(json.dumps(index))
            symlink_index["evidence"][0]["artifacts"][0]["path"] = link.name
            symlink_index["evidence"][0]["artifacts"][0]["byteLength"] = 8
            symlink_index["evidence"][0]["artifacts"][0]["sha256"] = sha256(b"outside!")
            write_index(symlink_index)
            expect_failure("ARTIFACT_PATH_ESCAPE", lambda: verify_index(index_path, core, [studio]))
            symlink_case = "symlink-escape"

        directory_symlink_case = "directory-symlink-escape:SKIPPED (symlink creation unavailable)"
        outside_directory = root / "outside-directory"
        outside_directory.mkdir()
        outside_directory_file = outside_directory / "payload.bin"
        outside_directory_file.write_bytes(b"directory-escape")
        directory_link = core / "outside-link-directory"
        try:
            os.symlink(str(outside_directory), str(directory_link), target_is_directory=True)
        except (NotImplementedError, OSError):
            pass
        else:
            directory_symlink_index = json.loads(json.dumps(index))
            directory_symlink_index["evidence"][0]["artifacts"][0] = {
                "path": "outside-link-directory/payload.bin",
                "byteLength": len(b"directory-escape"),
                "sha256": sha256(b"directory-escape"),
            }
            write_index(directory_symlink_index)
            expect_failure("ARTIFACT_PATH_ESCAPE", lambda: verify_index(index_path, core, [studio]))
            directory_symlink_case = "directory-symlink-escape"

        relative.write_bytes(b"mutated!")
        write_index(index)
        expect_failure("ARTIFACT_PIN_MISMATCH", lambda: verify_index(index_path, core, [studio]))
        relative.write_bytes(b"core-pin")

        promoted_index = json.loads(json.dumps(index))
        promoted_index["qualificationAccepted"] = True
        write_index(promoted_index)
        expect_failure("QUALIFICATION_PROMOTED", lambda: verify_index(index_path, core, [studio]))

        promoted_top_status = json.loads(json.dumps(index))
        promoted_top_status["status"] = "Qualified"
        write_index(promoted_top_status)
        expect_failure("TOP_STATUS_PROMOTED", lambda: verify_index(index_path, core, [studio]))

        promoted_evidence = json.loads(json.dumps(index))
        promoted_evidence["evidence"][0]["status"] = "CandidateOnly/Admitted"
        write_index(promoted_evidence)
        expect_failure("EVIDENCE_STATUS_PROMOTED", lambda: verify_index(index_path, core, [studio]))

        return {"status": "PASS_SELF_TEST", "checks": checks,
                "cases": ["valid-relative-and-explicit-external-roots", "missing-artifact",
                          "path-escape", symlink_case, directory_symlink_case, "byte-mutation",
                          "hyphenated-not-admitted", "qualification-promotion",
                          "top-status-promotion", "evidence-status-promotion"]}


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--index-path", type=Path)
    parser.add_argument("--core-root", type=Path)
    parser.add_argument("--allowed-root", type=Path, action="append", default=[])
    parser.add_argument("--self-test", action="store_true")
    args = parser.parse_args()
    if args.self_test:
        if args.index_path is not None or args.core_root is not None or args.allowed_root:
            parser.error("--self-test cannot be combined with index/root arguments")
        try:
            print(json.dumps(self_test(), indent=2))
            return 0
        except Exception as exc:  # self-test is a standalone CLI contract
            print(json.dumps({"status": "FAIL_SELF_TEST", "error": str(exc)}), file=sys.stderr)
            return 1
    if args.index_path is None or args.core_root is None or not args.allowed_root:
        parser.error("--index-path, --core-root and at least one explicit --allowed-root are required")
    try:
        result = verify_index(args.index_path, args.core_root, args.allowed_root)
        print(json.dumps(result, indent=2))
        return 0
    except VerificationError as exc:
        failure = {"schema": "circuitweave.qualification-preflight-index-verification/v1",
                   "status": "FAIL_PREQUALIFICATION_INDEX_VERIFICATION",
                   "errorCode": exc.code, "error": str(exc), **exc.details}
        print(json.dumps(failure, indent=2), file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
