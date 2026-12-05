"""Experimental closed reader for ADR-0023 policy session v1."""
from dataclasses import dataclass
import json
import re

SCHEMA = "circuitweave.csharp-hls-run-policy/v1"
MODES = {"Prototype", "Engineering", "Qualification"}
HEX = re.compile(r"^[0-9a-f]{64}$")

class Refusal(ValueError):
    pass

@dataclass(frozen=True)
class PolicySession:
    run_id: str
    requested_mode: str
    snapshot_sha256: str
    producer_id: str
    semantic_profile: str

@dataclass(frozen=True)
class PolicyResult:
    session: PolicySession
    effective_mode: str
    disposition: str
    checks: tuple
    stage_results: tuple


def _object(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise Refusal("duplicate member")
        result[key] = value
    return result


def _exact_members(value, expected, label):
    if type(value) is not dict or set(value) != set(expected):
        raise Refusal(f"invalid {label} members")


def _string(value, label):
    if not isinstance(value, str) or not value or value != value.strip():
        raise Refusal(f"invalid {label}")
    return value


def parse_session(data: bytes, caller_mode: str) -> PolicySession:
    if type(data) is not bytes:
        raise Refusal("invalid payload")
    try:
        doc = json.loads(data.decode("utf-8"), object_pairs_hook=_object,
                         parse_constant=lambda _: (_ for _ in ()).throw(Refusal("invalid number")))
    except (UnicodeDecodeError, json.JSONDecodeError) as error:
        raise Refusal("malformed JSON") from error
    _exact_members(doc, {"schemaVersion", "runId", "requestedMode", "snapshotSha256",
                         "producerId", "semanticProfile"}, "session")
    if doc["schemaVersion"] != SCHEMA:
        raise Refusal("unsupported schema")
    mode = _string(doc["requestedMode"], "requested mode")
    if mode not in MODES or caller_mode not in MODES or mode != caller_mode:
        raise Refusal("mode mismatch or unknown mode")
    digest = doc["snapshotSha256"]
    if not isinstance(digest, str) or HEX.fullmatch(digest) is None:
        raise Refusal("invalid snapshot digest")
    return PolicySession(_string(doc["runId"], "run id"), mode, digest,
                         _string(doc["producerId"], "producer id"),
                         _string(doc["semanticProfile"], "semantic profile"))


def parse_result(data: bytes, expected: PolicySession) -> PolicyResult:
    try:
        doc = json.loads(data.decode("utf-8"), object_pairs_hook=_object,
                         parse_constant=lambda _: (_ for _ in ()).throw(Refusal("invalid number")))
    except (UnicodeDecodeError, json.JSONDecodeError) as error:
        raise Refusal("malformed JSON") from error
    _exact_members(doc, {"schemaVersion", "runId", "requestedMode", "effectiveMode",
                         "snapshotSha256", "producerId", "semanticProfile", "disposition",
                         "checks", "stageResults"}, "result")
    if doc["schemaVersion"] != SCHEMA:
        raise Refusal("unsupported schema")
    session = PolicySession(_string(doc["runId"], "run id"),
        _string(doc["requestedMode"], "requested mode"), doc["snapshotSha256"],
        _string(doc["producerId"], "producer id"), _string(doc["semanticProfile"], "semantic profile"))
    effective = _string(doc["effectiveMode"], "effective mode")
    if session != expected or effective != expected.requested_mode:
        raise Refusal("session or effective mode mismatch")
    disposition = _string(doc["disposition"], "disposition")
    if disposition != "CandidateOnly":
        raise Refusal("experimental reader cannot admit status")
    checks = doc["checks"]
    stages = doc["stageResults"]
    if not isinstance(checks, list) or not isinstance(stages, list):
        raise Refusal("invalid checks or stages")
    check_ids = set()
    for check in checks:
        _exact_members(check, {"id", "reason", "outcome"}, "check")
        check_id = _string(check["id"], "check id")
        reason = _string(check["reason"], "check reason")
        outcome = _string(check["outcome"], "check outcome")
        if check_id in check_ids or reason not in {
            "RequiredInput", "Semantic", "Integrity", "Schema", "Isolation",
            "Provenance", "Qualification"
        } or outcome not in {"Passed", "Warning", "Refused", "NotRun"}:
            raise Refusal("invalid or duplicate check")
        if outcome == "Warning" and reason not in {"Provenance", "Qualification"}:
            raise Refusal("blocking reason cannot be warning")
        if outcome == "Warning" and effective == "Qualification":
            raise Refusal("qualification cannot accept warning")
        check_ids.add(check_id)
    stage_ids = set()
    for stage in stages:
        _exact_members(stage, {"id", "outcome"}, "stage")
        stage_id = _string(stage["id"], "stage id")
        outcome = _string(stage["outcome"], "stage outcome")
        if stage_id in stage_ids or outcome not in {
            "NotRun", "Passed", "Refused", "Failed", "Cancelled", "Timeout"
        }:
            raise Refusal("invalid or duplicate stage")
        stage_ids.add(stage_id)
    return PolicyResult(session, effective, disposition, tuple(checks), tuple(stages))
