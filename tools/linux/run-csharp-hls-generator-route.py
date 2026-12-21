#!/usr/bin/env python3
"""Run the Core-owned C# HLS generator route on a qualified Linux host.

This entry point is intentionally root-only. It freezes a generator request, invokes
the budget+observer wrapper in this same process tree, verifies and attaches the
signed result, and creates the semantic request from the exact attached capture.
"""
import argparse
import base64
import hashlib
import io
import json
import os
from pathlib import Path
import signal
import stat
import subprocess
import sys
import tempfile
import zipfile

MAX_CAPTURE = 384 * 1024 * 1024
MAX_GENERATOR_REQUEST = 768 * 1024 * 1024
MAX_GENERATOR_MANIFEST = 24 * 1024 * 1024
MAX_GENERATOR_ATTESTATION = 1024 * 1024
OBSERVATION_LIMITS = {
    "generatorRequest": MAX_GENERATOR_REQUEST,
    "manifest": MAX_GENERATOR_MANIFEST,
    "attestation": MAX_GENERATOR_ATTESTATION,
}
MAX_CONTEXT = 12 * 1024 * 1024
MAX_PINS = 64 * 1024
MAX_RECEIPT = 128 * 1024
MAX_OBSERVATION_BUNDLE_BYTES = 1024 * 1024 * 1024
MAX_OBSERVATION_SOURCE_BYTES_PER_NODE = 16 * 1024 * 1024
MAX_PROJECT_NODES = 64
MAX_PROJECT_DEPTH = 6
MAX_TOTAL_GENERATED_SOURCES = 8192
SCHEMA = "circuitweave.csharp-hls-generator-route-receipt/v2"
STEP_FIELDS = {
    "projectId", "inputCaptureSha256", "generatorRequestSha256", "requestDigest",
    "inputSnapshotSha256", "manifestSha256", "attestationSha256",
    "hostBudgetAttestationSha256", "isolationReceiptSha256", "generatedSourceCount",
    "zeroOutputObserved", "evidence", "execution", "attachedCaptureSha256",
}


def sha(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def digest(value: str, name: str) -> str:
    if len(value) != 64 or any(c not in "0123456789abcdefABCDEF" for c in value):
        raise ValueError(f"{name} must be a SHA-256 digest")
    return value.lower()


def unique_object(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError("duplicate JSON property: " + key)
        result[key] = value
    return result


def read_bytes(path: Path, limit: int, name: str) -> bytes:
    info = path.lstat()
    if not stat.S_ISREG(info.st_mode) or info.st_size < 1 or info.st_size > limit:
        raise ValueError(f"{name} is linked, not a regular file, or outside its byte bound")
    def open_regular(name, flags):
        return os.open(name, flags | getattr(os, "O_NOFOLLOW", 0) | getattr(os, "O_NONBLOCK", 0))

    with open(path, "rb", opener=open_regular) as stream:
        opened = os.fstat(stream.fileno())
        if not os.path.samestat(info, opened) or opened.st_size != info.st_size:
            raise ValueError(f"{name} changed before opening")
        data = stream.read(info.st_size)
        if stream.read(1):
            raise ValueError(f"{name} grew while being read")
    if len(data) != info.st_size or len(data) > limit:
        raise ValueError(f"{name} changed while being read or exceeded its byte bound")
    return data


def private_directory(path: Path) -> None:
    info = path.lstat()
    if not stat.S_ISDIR(info.st_mode) or info.st_uid != 0 or stat.S_IMODE(info.st_mode) & 0o077:
        raise ValueError("work directory must be an existing root-owned private directory")


def canonical_file(path: Path, name: str) -> Path:
    if not path.is_absolute() or path.resolve(strict=True) != path or not path.is_file():
        raise ValueError(f"{name} must be a canonical absolute regular file")
    return path


def canonical_directory(path: Path, name: str) -> Path:
    if not path.is_absolute() or path.resolve(strict=True) != path or not path.is_dir():
        raise ValueError(f"{name} must be a canonical absolute directory")
    return path


def analyzer_node_plan(capture_doc):
    """Return analyzer-bearing project nodes in dependency-first order, then root."""
    if not isinstance(capture_doc, dict) or not isinstance(capture_doc.get("snapshot"), dict):
        raise ValueError("capture snapshot is malformed")
    snapshot = capture_doc["snapshot"]
    project_ids = set()
    result = []
    visited = 0

    def visit(node, depth):
        nonlocal visited
        if not isinstance(node, dict) or depth > MAX_PROJECT_DEPTH:
            raise ValueError("captured ProjectReference node is malformed or too deep")
        visited += 1
        if visited > MAX_PROJECT_NODES:
            raise ValueError("captured ProjectReference graph exceeds its node bound")
        project_id = node.get("projectId")
        if not isinstance(project_id, str) or not project_id or len(project_id) > 256 or project_id in project_ids:
            raise ValueError("captured ProjectReference project IDs are missing, oversized or duplicated")
        project_ids.add(project_id)
        inputs = node.get("generatorInputs")
        if inputs is not None and not isinstance(inputs, dict):
            raise ValueError("captured generator inputs are malformed")
        analyzers = inputs.get("analyzers", []) if isinstance(inputs, dict) else []
        if not isinstance(analyzers, list):
            raise ValueError("captured analyzer list is malformed")
        children = node.get("projectReferences", [])
        if not isinstance(children, list):
            raise ValueError("captured nested ProjectReference list is malformed")
        for child in children:
            visit(child, depth + 1)
        if analyzers:
            if node.get("generatorObservation") is not None or node.get("generatorAttestation") is not None or node.get("generatedSources") is not None:
                raise ValueError("analyzer-bearing ProjectReference is already observed; route requires a fresh unobserved node")
            result.append(project_id)

    nodes = snapshot.get("projectReferences", [])
    if not isinstance(nodes, list):
        raise ValueError("capture project graph is malformed")
    for node in nodes:
        visit(node, 1)
    root_inputs = snapshot.get("generatorInputs")
    if root_inputs is not None and not isinstance(root_inputs, dict):
        raise ValueError("root generator inputs are malformed")
    root_analyzers = root_inputs.get("analyzers", []) if isinstance(root_inputs, dict) else []
    if not isinstance(root_analyzers, list):
        raise ValueError("root analyzer list is malformed")
    if root_analyzers:
        if snapshot.get("generatorObservation") is not None or snapshot.get("generatorAttestation") is not None or snapshot.get("generatedSources") is not None:
            raise ValueError("root analyzer inputs are already observed; route requires a fresh unobserved root")
        result.append(None)
    if not result:
        raise ValueError("capture has no unobserved analyzer-bearing project nodes")
    return result


def validate_step_chain(steps, initial_capture_sha, final_capture_sha):
    if not isinstance(steps, list) or not steps or len(steps) > MAX_PROJECT_NODES + 1:
        raise ValueError("generator route step list is empty or exceeds the bounded graph size")
    current_sha = digest(initial_capture_sha, "initial capture SHA-256")
    seen_project_ids = set()
    isolation_receipts = set()
    total_sources = 0
    root_seen = False
    for index, step in enumerate(steps):
        if not isinstance(step, dict) or set(step) != STEP_FIELDS:
            raise ValueError("generator route step has missing or unknown fields")
        project_id = step["projectId"]
        if project_id is None:
            if root_seen or index != len(steps) - 1:
                raise ValueError("root generator step must occur once and after all ProjectReference steps")
            root_seen = True
        elif (not isinstance(project_id, str) or not project_id or len(project_id) > 256 or
              project_id in seen_project_ids):
            raise ValueError("generator route project IDs are malformed or duplicated")
        else:
            seen_project_ids.add(project_id)
        if digest(step["inputCaptureSha256"], "step input capture SHA-256") != current_sha:
            raise ValueError("generator route receipt contains a broken capture SHA chain")
        current_sha = digest(step["attachedCaptureSha256"], "step output capture SHA-256")
        for field in ("generatorRequestSha256", "requestDigest", "inputSnapshotSha256", "manifestSha256",
                      "attestationSha256", "hostBudgetAttestationSha256"):
            digest(step[field], field)
        isolation = digest(step["isolationReceiptSha256"], "isolationReceiptSha256")
        if isolation in isolation_receipts:
            raise ValueError("generator route steps must have distinct isolation receipts")
        isolation_receipts.add(isolation)
        count = step["generatedSourceCount"]
        if (not isinstance(count, int) or isinstance(count, bool) or count < 0 or count > 2048 or
            step["zeroOutputObserved"] is not (count == 0) or
            step["evidence"] != "StructuralOnly" or step["execution"] != "NotEstablished"):
            raise ValueError("generator route step has inconsistent count or evidence state")
        total_sources += count
        if total_sources > MAX_TOTAL_GENERATED_SOURCES:
            raise ValueError("generator route exceeds the captured graph generated-source bound")
    if current_sha != digest(final_capture_sha, "final capture SHA-256"):
        raise ValueError("generator route receipt does not bind the final attached capture")
    return True


def run_json(command, maximum_output=1024 * 1024):
    with tempfile.TemporaryFile() as out, tempfile.TemporaryFile() as err:
        process = subprocess.Popen(command, stdin=subprocess.DEVNULL, stdout=out, stderr=err,
                                   close_fds=True, start_new_session=True)
        try:
            return_code = process.wait(timeout=20 * 60)
        except subprocess.TimeoutExpired:
            os.killpg(process.pid, signal.SIGKILL)
            process.wait()
            raise ValueError("Core route command exceeded its 20 minute bound")
        if os.fstat(out.fileno()).st_size > maximum_output or os.fstat(err.fileno()).st_size > maximum_output:
            raise ValueError("route command exceeded its bounded output capture")
        out.seek(0)
        err.seek(0)
        stdout = out.read(maximum_output + 1)
        stderr = err.read(maximum_output + 1)
    if return_code != 0:
        diagnostic = (stderr + b" " + stdout).decode("utf-8", "replace").strip()
        raise ValueError(f"route command refused (exit {return_code}): {diagnostic[:768]}")
    value = json.loads(stdout, object_pairs_hook=unique_object)
    if not isinstance(value, dict):
        raise ValueError("route command returned a non-object response")
    return value


def run_observer(command, maximum_output=1024 * 1024):
    with tempfile.TemporaryFile() as out, tempfile.TemporaryFile() as err:
        process = subprocess.Popen(command, stdin=subprocess.DEVNULL, stdout=out, stderr=err,
                                   close_fds=True, start_new_session=True)
        try:
            return_code = process.wait(timeout=20 * 60)
        except subprocess.TimeoutExpired:
            os.killpg(process.pid, signal.SIGKILL)
            process.wait()
            raise ValueError("generator observer exceeded its 20 minute bound")
        if os.fstat(out.fileno()).st_size > maximum_output or os.fstat(err.fileno()).st_size > maximum_output:
            raise ValueError("observer wrapper exceeded its bounded output capture")
        out.seek(0)
        err.seek(0)
        stdout = out.read(maximum_output + 1)
        stderr = err.read(maximum_output + 1)
    if return_code != 0:
        diagnostic = (stderr + b" " + stdout).decode("utf-8", "replace").strip()
        raise ValueError(f"generator observer refused (exit {return_code}): {diagnostic[:768]}")
    lines = stdout.decode("utf-8", "strict").splitlines()
    budget_lines = [line.partition("=")[2] for line in lines if line.startswith("budgetAttestationSha256=")]
    json_lines = [line for line in lines if line.startswith("{")]
    if len(budget_lines) != 1 or len(json_lines) != 1:
        raise ValueError("observer wrapper did not return exactly one budget pin and one JSON result")
    return json.loads(json_lines[0], object_pairs_hook=unique_object), digest(budget_lines[0], "host budget attestation SHA-256")


def atomic_new(path: Path, data: bytes) -> None:
    if path.exists() or path.is_symlink():
        raise ValueError("route output must be a new file")
    temporary = path.with_name(path.name + ".tmp-" + os.urandom(8).hex())
    try:
        with temporary.open("xb") as stream:
            stream.write(data)
            stream.flush()
            os.fsync(stream.fileno())
        os.link(temporary, path)
        try:
            temporary.unlink()
        except OSError:
            path.unlink(missing_ok=True)
            raise
    finally:
        try:
            temporary.unlink()
        except FileNotFoundError:
            pass


def build_observation_bundle(steps, observations, receipt_bytes):
    """Build deterministic, bounded raw generator evidence bound to receipt step pins."""
    if not isinstance(steps, list) or not steps or len(steps) > MAX_PROJECT_NODES + 1:
        raise ValueError("observation bundle step count is empty or outside its bound")
    if not isinstance(observations, list) or len(observations) != len(steps):
        raise ValueError("observation bundle evidence count differs from the route receipt")
    route_receipt_sha = sha(receipt_bytes)
    receipt = json.loads(receipt_bytes, object_pairs_hook=unique_object)
    if (not isinstance(receipt, dict) or receipt.get("schema") != SCHEMA or
            receipt.get("steps") != steps):
        raise ValueError("observation bundle is not bound to the exact v2 route receipt steps")
    validate_step_chain(steps, receipt.get("captureSha256", ""), receipt.get("attachedCaptureSha256", ""))
    key_id = receipt.get("attestationKeyId")
    if not isinstance(key_id, str) or not key_id:
        raise ValueError("observation bundle route receipt is missing its attestation key identity")

    payloads = []
    bundle_steps = []
    total_bytes = 0
    for index, (step, observed) in enumerate(zip(steps, observations, strict=True)):
        if not isinstance(observed, dict) or set(observed) != {"generatorRequest", "manifest", "attestation"}:
            raise ValueError("observation bundle step is missing a required raw evidence document")
        names = {
            "generatorRequest": f"nodes/{index:02d}/generator-request.json",
            "manifest": f"nodes/{index:02d}/manifest.json",
            "attestation": f"nodes/{index:02d}/attestation.json",
        }
        file_rows = {}
        for key, path in names.items():
            data = observed[key]
            if not isinstance(data, bytes) or not data:
                raise ValueError("observation bundle contains a missing or invalid evidence document")
            if len(data) > OBSERVATION_LIMITS[key]:
                raise ValueError("observation bundle evidence document exceeds its byte bound")
            total_bytes += len(data)
            if total_bytes > MAX_OBSERVATION_BUNDLE_BYTES:
                raise ValueError("observation bundle uncompressed contents exceed the 1 GiB bound")
            file_rows[key] = {"path": path, "byteLength": len(data), "sha256": sha(data)}
            payloads.append((path, data))

        request_sha = file_rows["generatorRequest"]["sha256"]
        manifest_sha = file_rows["manifest"]["sha256"]
        attestation_sha = file_rows["attestation"]["sha256"]
        if (request_sha != step["generatorRequestSha256"] or
                manifest_sha != step["manifestSha256"] or
                attestation_sha != step["attestationSha256"]):
            raise ValueError("observation bundle document SHA differs from its route receipt step pin")
        manifest = json.loads(observed["manifest"], object_pairs_hook=unique_object)
        if (not isinstance(manifest, dict) or
                manifest.get("schema") != "circuitweave.csharp-hls-generated-source-manifest/v1" or
                manifest.get("sandboxRequestSha256") != step["requestDigest"] or
                manifest.get("inputSnapshotSha256") != step["inputSnapshotSha256"] or
                manifest.get("evidence") != "StructuralOnly" or
                manifest.get("execution") != "NotEstablished"):
            raise ValueError("observation bundle manifest does not match the route request and evidence pins")
        sources = manifest.get("sources")
        if (not isinstance(sources, list) or len(sources) != step["generatedSourceCount"] or
                len(sources) > 2048 or step["zeroOutputObserved"] is not (len(sources) == 0)):
            raise ValueError("observation bundle source count differs from its route receipt step")
        seen_paths = set()
        total_source_bytes = 0
        for source in sources:
            if not isinstance(source, dict):
                raise ValueError("observation bundle generated source entry is malformed")
            source_path = source.get("path")
            source_sha = source.get("sha256")
            encoded = source.get("base64")
            if (not isinstance(source_path, str) or not source_path or source_path in seen_paths or
                    not isinstance(source_sha, str) or not isinstance(encoded, str)):
                raise ValueError("observation bundle generated source identity is missing or duplicated")
            seen_paths.add(source_path)
            try:
                source_bytes = base64.b64decode(encoded, validate=True)
            except (ValueError, TypeError) as error:
                raise ValueError("observation bundle generated source bytes are not valid base64") from error
            if sha(source_bytes) != digest(source_sha, "generated source SHA-256"):
                raise ValueError("observation bundle generated source bytes differ from their manifest SHA")
            total_source_bytes += len(source_bytes)
            if total_source_bytes > MAX_OBSERVATION_SOURCE_BYTES_PER_NODE:
                raise ValueError("observation bundle generated source payload exceeds its 16 MiB node bound")

        attestation = json.loads(observed["attestation"], object_pairs_hook=unique_object)
        if (not isinstance(attestation, dict) or
                attestation.get("schema") != "circuitweave.roslyn-generator-execution-attestation/v1" or
                attestation.get("requestDocumentSha256") != request_sha or
                attestation.get("requestDigest") != step["requestDigest"] or
                attestation.get("inputSnapshotSha256") != step["inputSnapshotSha256"] or
                attestation.get("manifestSha256") != manifest_sha or
                attestation.get("hostBudgetAttestationSha256") != step["hostBudgetAttestationSha256"] or
                attestation.get("keyId") != key_id or
                attestation.get("generatedSourceCount") != len(sources) or
                attestation.get("isolationReceiptSha256") != step["isolationReceiptSha256"]):
            raise ValueError("observation bundle signed attestation differs from its route receipt step")
        bundle_steps.append({
            "index": index,
            "projectId": step["projectId"],
            "inputCaptureSha256": step["inputCaptureSha256"],
            "generatorRequestSha256": request_sha,
            "requestDigest": step["requestDigest"],
            "inputSnapshotSha256": step["inputSnapshotSha256"],
            "manifestSha256": manifest_sha,
            "attestationSha256": attestation_sha,
            "generatedSourceCount": len(sources),
            "zeroOutputObserved": len(sources) == 0,
            "attachedCaptureSha256": step["attachedCaptureSha256"],
            "files": file_rows,
        })

    bundle_doc = {
        "schema": "circuitweave.csharp-hls-generator-observation-bundle/v1",
        "routeReceiptSha256": route_receipt_sha,
        "steps": bundle_steps,
    }
    bundle_json = (json.dumps(bundle_doc, ensure_ascii=False, separators=(",", ":")) + "\n").encode("utf-8")
    total_bytes += len(bundle_json)
    if total_bytes > MAX_OBSERVATION_BUNDLE_BYTES:
        raise ValueError("observation bundle uncompressed contents exceed the 1 GiB bound")
    entries = [("bundle.json", bundle_json), *payloads]
    # ZIP_STORED, ASCII paths, seekable stream, no extras/comments or ZIP64
    # records under the 1 GiB / 196 entry caps. Include both copies of each name.
    overhead = 22 + sum(30 + 46 + 2 * len(name.encode("ascii")) for name, _ in entries)
    if total_bytes + overhead > MAX_OBSERVATION_BUNDLE_BYTES:
        raise ValueError("observation bundle archive exceeds the 1 GiB bound")
    stream = io.BytesIO()
    with zipfile.ZipFile(stream, "w", compression=zipfile.ZIP_STORED, allowZip64=True) as archive:
        for name, data in entries:
            info = zipfile.ZipInfo(name, date_time=(1980, 1, 1, 0, 0, 0))
            info.compress_type = zipfile.ZIP_STORED
            info.create_system = 3
            info.external_attr = (stat.S_IFREG | 0o600) << 16
            info.flag_bits = 0
            archive.writestr(info, data)
    result = stream.getvalue()
    if len(result) > MAX_OBSERVATION_BUNDLE_BYTES:
        raise ValueError("observation bundle archive exceeds the 1 GiB bound")
    return result


def run_generator_node(project_id, index, capture_path, input_capture_sha, pins_path, work,
                       args, cli_sha, pub_sha, remaining_bytes=MAX_OBSERVATION_BUNDLE_BYTES, inventory=None):
    suffix = f"{index:02d}"
    req = work / f"generator-request-{suffix}.json"
    manifest = work / f"manifest-{suffix}.json"
    attestation = work / f"attestation-{suffix}.json"
    attached = work / f"attached-capture-{suffix}.json"
    request_command = [str(args.dotnet), str(args.core_cli), "csharp-hls", "generator-request",
        "--capture", str(capture_path), "--capture-sha256", input_capture_sha,
        "--pins", str(pins_path), "--output", str(req)]
    if project_id is not None:
        request_command.extend(["--project-id", project_id])
    req_result = run_json(request_command)
    req_bytes = read_bytes(req, min(16 * 1024 * 1024 if inventory is not None else MAX_GENERATOR_REQUEST, remaining_bytes), "frozen generator request")
    remaining_bytes -= len(req_bytes)
    req_sha = sha(req_bytes)
    if req_result.get("status") != "GeneratorRequestCreated" or req_result.get("requestDocumentSha256") != req_sha:
        raise ValueError("Core generator-request response does not bind its frozen output")
    if req_result.get("captureSha256") != input_capture_sha or req_result.get("projectId") != project_id:
        raise ValueError("Core generator-request response is bound to another capture or project node")
    input_sha = digest(req_result.get("inputSnapshotSha256", ""), "input snapshot SHA-256")
    request_digest = digest(req_result.get("requestDigest", ""), "generator request digest")
    if inventory is not None:
        inventory.add(req_bytes, req_sha)
    observe, budget_sha = run_observer([str(args.observer_wrapper), "--dotnet", str(args.dotnet),
        "--core-cli", str(args.core_cli), "--core-cli-sha256", cli_sha,
        "--request", str(req), "--request-sha256", req_sha,
        "--input-snapshot-sha256", input_sha,
        "--runtime-root", str(args.generator_runtime_root), "--driver-root", str(args.driver_root),
        "--bwrap", str(args.bwrap), "--cgroup-root", str(args.cgroup_root),
        "--staging-root", str(args.work_root), "--signing-key", str(args.signing_key),
        "--budget-directory", str(args.budget_directory),
        "--signing-key-id", args.signing_key_id,
        "--attestation-output", str(attestation), "--manifest-output", str(manifest)])
    manifest_bytes = read_bytes(manifest, min(MAX_GENERATOR_MANIFEST, remaining_bytes), "generator manifest")
    remaining_bytes -= len(manifest_bytes)
    attestation_bytes = read_bytes(attestation, min(MAX_GENERATOR_ATTESTATION, remaining_bytes), "generator attestation")
    manifest_sha = sha(manifest_bytes)
    attestation_sha = sha(attestation_bytes)
    manifest_doc = json.loads(manifest_bytes, object_pairs_hook=unique_object)
    attestation_doc = json.loads(attestation_bytes, object_pairs_hook=unique_object)
    if (observe.get("status") != "GeneratorObservationCreated" or
        observe.get("manifestSha256") != manifest_sha or
        observe.get("attestationSha256") != attestation_sha or
        observe.get("requestDigest") != request_digest or
        observe.get("inputSnapshotSha256") != input_sha or
        observe.get("attestationKeyId") != args.signing_key_id):
        raise ValueError("observer response does not bind request, manifest and attestation")
    if (attestation_doc.get("schema") != "circuitweave.roslyn-generator-execution-attestation/v1" or
        attestation_doc.get("hostBudgetAttestationSha256") != budget_sha or
        attestation_doc.get("requestDocumentSha256") != req_sha or
        attestation_doc.get("requestDigest") != request_digest or
        attestation_doc.get("inputSnapshotSha256") != input_sha or
        attestation_doc.get("manifestSha256") != manifest_sha or
        attestation_doc.get("keyId") != args.signing_key_id or
        not isinstance(attestation_doc.get("isolationReceiptSha256"), str)):
        raise ValueError("signed generator attestation does not bind the route artifacts and budget")
    sources = manifest_doc.get("sources") if isinstance(manifest_doc, dict) else None
    if (not isinstance(sources, list) or len(sources) > 2048 or
        manifest_doc.get("schema") != "circuitweave.csharp-hls-generated-source-manifest/v1" or
        manifest_doc.get("sandboxRequestSha256") != request_digest):
        raise ValueError("generator manifest source list is malformed or exceeds its bound")
    observed_count = len(sources)
    if (attestation_doc.get("generatedSourceCount") != observed_count or
        observe.get("generatedSourceCount") != observed_count or
        observe.get("zeroOutputObserved") != (observed_count == 0) or
        manifest_doc.get("inputSnapshotSha256") != input_sha or
        manifest_doc.get("evidence") != "StructuralOnly" or
        manifest_doc.get("execution") != "NotEstablished"):
        raise ValueError("generator observation count, snapshot or evidence state is inconsistent")
    attach_command = [str(args.dotnet), str(args.core_cli), "csharp-hls", "attach-generated",
        "--capture", str(capture_path), "--capture-sha256", input_capture_sha,
        "--request", str(req), "--request-sha256", req_sha,
        "--manifest", str(manifest), "--manifest-sha256", manifest_sha,
        "--attestation", str(attestation), "--attestation-sha256", attestation_sha,
        "--trusted-public-key", str(args.trusted_public_key),
        "--trusted-public-key-sha256", pub_sha, "--trusted-key-id", args.signing_key_id,
        "--output", str(attached)]
    if project_id is not None:
        attach_command.extend(["--project-id", project_id])
    attach_result = run_json(attach_command)
    attached_bytes = read_bytes(attached, MAX_CAPTURE, "attached capture")
    attached_sha = sha(attached_bytes)
    if (attach_result.get("outputSha256") != attached_sha or
        attach_result.get("captureSha256") != input_capture_sha or
        attach_result.get("projectId") != project_id):
        raise ValueError("Core attach-generated response does not bind the expected capture and node")
    step = {
        "projectId": project_id,
        "inputCaptureSha256": input_capture_sha,
        "generatorRequestSha256": req_sha,
        "requestDigest": request_digest,
        "inputSnapshotSha256": input_sha,
        "manifestSha256": manifest_sha,
        "attestationSha256": attestation_sha,
        "hostBudgetAttestationSha256": budget_sha,
        "isolationReceiptSha256": digest(attestation_doc["isolationReceiptSha256"], "isolation receipt SHA-256"),
        "generatedSourceCount": observed_count,
        "zeroOutputObserved": observed_count == 0,
        "evidence": observe.get("evidence"),
        "execution": observe.get("execution"),
        "attachedCaptureSha256": attached_sha,
    }
    observation = {
        "generatorRequest": req_bytes,
        "manifest": manifest_bytes,
        "attestation": attestation_bytes,
    }
    return attached, attached_sha, step, observation


class RequestInventory:
    """Freeze each Core input before its observer runs, independently of attached claims."""
    def __init__(self):
        self.data = bytearray(b'{"schema":"circuitweave.csharp-hls-generator-request-pins/v1","requests":[')
        self.pins = set()

    def add(self, raw, pin):
        if not 2 <= len(raw) <= 16 * 1024 * 1024 or pin in self.pins or len(self.pins) >= 256:
            raise ValueError("duplicate or oversized Core generator request inventory")
        if self.pins:
            self.data.extend(b',')
        self.pins.add(pin)
        self.data.extend(b'{"sha256":"' + pin.encode("ascii") + b'","base64":"')
        if len(self.data) + 4 * ((len(raw) + 2) // 3) + 4 > 32 * 1024 * 1024:
            raise ValueError("generator request inventory exceeds the Core admission bound")
        self.data.extend(base64.b64encode(raw))
        self.data.extend(b'"}')

    def finish(self, steps):
        if not steps or len(self.pins) != len(steps) or self.pins != {s["generatorRequestSha256"] for s in steps}:
            raise ValueError("generator request inventory differs from the completed route")
        self.data.extend(b']}')
        return bytes(self.data)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--capture", required=True, type=Path)
    parser.add_argument("--capture-sha256", required=True)
    parser.add_argument("--context", required=True, type=Path)
    parser.add_argument("--host-pins", required=True, type=Path)
    parser.add_argument("--host-pins-sha256", required=True)
    parser.add_argument("--dotnet", required=True, type=Path)
    parser.add_argument("--generator-runtime-root", required=True, type=Path,
                        help="exact SDK runtime root used by the frozen generator request host")
    parser.add_argument("--core-cli", required=True, type=Path)
    parser.add_argument("--core-cli-sha256", required=True)
    parser.add_argument("--observer-wrapper", required=True, type=Path)
    parser.add_argument("--runtime-root", required=True, type=Path)
    parser.add_argument("--driver-root", required=True, type=Path)
    parser.add_argument("--bwrap", required=True, type=Path)
    parser.add_argument("--cgroup-root", required=True, type=Path)
    parser.add_argument("--work-root", required=True, type=Path)
    parser.add_argument("--budget-directory", required=True, type=Path)
    parser.add_argument("--signing-key", required=True, type=Path)
    parser.add_argument("--signing-key-id", required=True)
    parser.add_argument("--trusted-public-key", required=True, type=Path)
    parser.add_argument("--trusted-public-key-sha256", required=True)
    parser.add_argument("--producer-image-sha256", required=True)
    parser.add_argument("--producer-source-snapshot-sha256", required=True)
    parser.add_argument("--attached-capture-output", required=True, type=Path)
    parser.add_argument("--request-output", required=True, type=Path)
    parser.add_argument("--receipt-output", required=True, type=Path)
    parser.add_argument("--observation-bundle-output", required=True, type=Path)
    args = parser.parse_args()

    try:
        if os.geteuid() != 0:
            raise ValueError("generator-route requires root in the pinned WSL distribution")
        capture_sha = digest(args.capture_sha256, "capture SHA-256")
        pins_sha = digest(args.host_pins_sha256, "host pins SHA-256")
        cli_sha = digest(args.core_cli_sha256, "Core CLI SHA-256")
        pub_sha = digest(args.trusted_public_key_sha256, "trusted public key SHA-256")
        producer_sha = digest(args.producer_image_sha256, "producer image SHA-256")
        source_sha = digest(args.producer_source_snapshot_sha256, "source snapshot SHA-256")
        if not args.signing_key_id or len(args.signing_key_id) > 128:
            raise ValueError("signing key ID is invalid")
        canonical_directory(args.work_root, "work root")
        private_directory(args.work_root)
        canonical_directory(args.runtime_root, "runtime root")
        canonical_directory(args.generator_runtime_root, "generator runtime root")
        canonical_directory(args.driver_root, "driver root")
        canonical_directory(args.cgroup_root, "delegated cgroup root")
        canonical_directory(args.budget_directory, "budget attestation directory")
        canonical_file(args.dotnet, "dotnet host")
        canonical_file(args.core_cli, "Core CLI")
        canonical_file(args.observer_wrapper, "observer wrapper")
        canonical_file(args.bwrap, "bwrap")
        canonical_file(args.signing_key, "root signing key")
        canonical_file(args.trusted_public_key, "trusted public key")
        if (args.runtime_root not in args.dotnet.parents or
                args.generator_runtime_root not in args.dotnet.parents or
                args.runtime_root not in args.generator_runtime_root.parents or
                args.driver_root not in args.core_cli.parents):
            raise ValueError("dotnet/Core CLI must belong to the externally pinned runtime/driver roots")
        if args.observer_wrapper != args.driver_root / "tools/linux/run-csharp-hls-generator-observe.py":
            raise ValueError("observer wrapper must be the locked Core driver entrypoint")
        capture = read_bytes(args.capture, MAX_CAPTURE, "capture")
        context = read_bytes(args.context, MAX_CONTEXT, "semantic context")
        pins = read_bytes(args.host_pins, MAX_PINS, "host pins")
        public_key = read_bytes(args.trusted_public_key, 16 * 1024, "trusted public key")
        if sha(capture) != capture_sha or sha(pins) != pins_sha or sha(public_key) != pub_sha:
            raise ValueError("an external input differs from its SHA-256 pin")
        if sha(read_bytes(args.core_cli, 512 * 1024 * 1024, "Core CLI")) != cli_sha:
            raise ValueError("Core CLI differs from its deployment SHA-256 pin")
        capture_doc = json.loads(capture, object_pairs_hook=unique_object)
        plan = analyzer_node_plan(capture_doc)
        outputs = (args.attached_capture_output, args.request_output, args.receipt_output,
                   args.observation_bundle_output)
        for output in outputs:
            if (output.exists() or output.is_symlink() or not output.parent.is_dir() or
                output.parent.resolve(strict=True) != output.parent):
                raise ValueError("all route outputs must be distinct new files in existing directories")
        if len(set(outputs)) != len(outputs):
            raise ValueError("route outputs must be distinct")

        with tempfile.TemporaryDirectory(prefix="cwhls-route-", dir=args.work_root) as temporary:
            work = Path(temporary)
            os.chmod(work, 0o700)
            cap = work / "capture.json"
            ctx = work / "context.json"
            hpins = work / "host-pins.json"
            final_request = work / "request.json"
            atomic_new(cap, capture)
            atomic_new(ctx, context)
            atomic_new(hpins, pins)
            frozen_requests = RequestInventory()
            steps = []
            observations = []
            current_capture = cap
            current_capture_sha = capture_sha
            remaining_bytes = MAX_OBSERVATION_BUNDLE_BYTES
            for index, project_id in enumerate(plan):
                current_capture, current_capture_sha, step, observation = run_generator_node(
                    project_id, index, current_capture, current_capture_sha, hpins,
                    work, args, cli_sha, pub_sha, remaining_bytes, frozen_requests)
                remaining_bytes -= sum(len(data) for data in observation.values())
                steps.append(step)
                observations.append(observation)
            attached = current_capture
            attached_bytes = read_bytes(current_capture, MAX_CAPTURE, "final attached capture")
            attached_sha = sha(attached_bytes)
            if attached_sha != current_capture_sha:
                raise ValueError("final attached capture changed after the last generator pass")
            validate_step_chain(steps, capture_sha, attached_sha)
            inventory = frozen_requests.finish(steps)
            inventory_path = work / "generator-request-pins.json"
            atomic_new(inventory_path, inventory)
            semantic_trust = [
                "--generator-request-pins", str(inventory_path),
                "--generator-request-pins-sha256", sha(inventory),
                "--generator-attestation-public-key", str(args.trusted_public_key),
                "--generator-attestation-public-key-sha256", pub_sha,
                "--generator-attestation-key-id", args.signing_key_id,
            ]
            bound_ctx = work / "bound-semantic-context-v1.json"
            bind_result = run_json([str(args.dotnet), str(args.core_cli), "csharp-hls", "bind-companion",
                "--capture", str(attached), "--capture-sha256", attached_sha,
                "--context", str(ctx), "--output", str(bound_ctx), *semantic_trust])
            bound_context_bytes = read_bytes(bound_ctx, 12 * 1024 * 1024, "bound semantic context")
            bound_context_sha = sha(bound_context_bytes)
            if (bind_result.get("status") != "Ready" or bind_result.get("code") != "CWHLS2010" or
                bind_result.get("contextSha256") != bound_context_sha):
                raise ValueError("Core companion binder response does not bind its canonical output")
            factory_result = run_json([str(args.dotnet), str(args.core_cli), "csharp-hls", "request-from-capture",
                "--capture", str(attached), "--capture-sha256", attached_sha,
                "--context", str(bound_ctx), "--output", str(final_request), *semantic_trust])
            request_bytes = read_bytes(final_request, MAX_GENERATOR_REQUEST, "final semantic request")
            final_sha = sha(request_bytes)
            if factory_result.get("status") != "Ready" or factory_result.get("requestSha256") != final_sha:
                raise ValueError("Core semantic factory response does not bind its final request")
            total_generated_sources = sum(step["generatedSourceCount"] for step in steps)
            receipt = {
                "schema": SCHEMA,
                "status": "Ready",
                "captureSha256": capture_sha,
                "hostPinsSha256": pins_sha,
                "attestationKeyId": args.signing_key_id,
                "trustedPublicKeySha256": pub_sha,
                "steps": steps,
                "attachedCaptureSha256": attached_sha,
                "finalHlsRequestSha256": final_sha,
                "producerImageSha256": producer_sha,
                "producerSourceSnapshotSha256": source_sha,
            }
            receipt_bytes = (json.dumps(receipt, ensure_ascii=False, separators=(",", ":")) + "\n").encode("utf-8")
            if len(receipt_bytes) > MAX_RECEIPT:
                raise ValueError("generator route receipt exceeds its 128 KiB bound")
            observation_bundle_bytes = build_observation_bundle(steps, observations, receipt_bytes)
            observation_bundle_sha = sha(observation_bundle_bytes)
            created = []
            try:
                atomic_new(args.attached_capture_output, attached_bytes)
                created.append(args.attached_capture_output)
                atomic_new(args.request_output, request_bytes)
                created.append(args.request_output)
                atomic_new(args.receipt_output, receipt_bytes)
                created.append(args.receipt_output)
                atomic_new(args.observation_bundle_output, observation_bundle_bytes)
                created.append(args.observation_bundle_output)
            except Exception:
                for path in created:
                    try:
                        path.unlink()
                    except FileNotFoundError:
                        pass
                raise
        print(json.dumps({"status": "Ready", "code": "CWHLS4000",
            "attachedCaptureSha256": attached_sha, "finalHlsRequestSha256": final_sha,
            "receiptSha256": sha(receipt_bytes),
            "observationBundleSha256": observation_bundle_sha,
            "observationBundleBytes": len(observation_bundle_bytes),
            "generatedSourceCount": total_generated_sources,
            "zeroOutputObserved": total_generated_sources == 0}, separators=(",", ":")))
        return 0
    except (OSError, ValueError, TypeError, KeyError, AttributeError) as error:
        message = str(error).replace("\n", " ")[:768]
        print(json.dumps({"status": "Refused", "code": "CWHLS4001", "message": message},
                         separators=(",", ":")), file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
