#!/usr/bin/env python3
"""Run the Core-owned single-root C# HLS generator route on a qualified Linux host.

This entry point is intentionally root-only. It freezes a generator request, invokes
the budget+observer wrapper in this same process tree, verifies and attaches the
signed result, and creates the semantic request from the exact attached capture.
"""
import argparse
import hashlib
import json
import os
from pathlib import Path
import signal
import shutil
import stat
import subprocess
import sys
import tempfile

MAX_CAPTURE = 384 * 1024 * 1024
MAX_CONTEXT = 12 * 1024 * 1024
MAX_PINS = 64 * 1024
MAX_RECEIPT = 32 * 1024
SCHEMA = "circuitweave.csharp-hls-generator-route-receipt/v1"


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
    data = path.read_bytes()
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


def node_has_analyzers(node) -> bool:
    if not isinstance(node, dict):
        raise ValueError("captured ProjectReference node is malformed")
    inputs = node.get("generatorInputs")
    if inputs is not None and not isinstance(inputs, dict):
        raise ValueError("captured generator inputs are malformed")
    if isinstance(inputs, dict) and inputs.get("analyzers"):
        return True
    children = node.get("projectReferences", [])
    if not isinstance(children, list):
        raise ValueError("captured nested ProjectReference list is malformed")
    return any(node_has_analyzers(child) for child in children)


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
                args.generator_runtime_root not in args.runtime_root.parents or
                args.driver_root not in args.core_cli.parents):
            raise ValueError("dotnet/Core CLI must belong to the externally pinned runtime/driver roots")
        if args.observer_wrapper != args.driver_root / "tools/linux/run-csharp-hls-generator-observe.py":
            raise ValueError("observer wrapper must be the locked Core driver entrypoint")
        capture = read_bytes(args.capture, MAX_CAPTURE, "capture")
        context = read_bytes(args.context, MAX_CONTEXT, "semantic context")
        pins = read_bytes(args.host_pins, MAX_PINS, "host pins")
        public_key = read_bytes(args.trusted_public_key, 64 * 1024, "trusted public key")
        if sha(capture) != capture_sha or sha(pins) != pins_sha or sha(public_key) != pub_sha:
            raise ValueError("an external input differs from its SHA-256 pin")
        if sha(read_bytes(args.core_cli, 512 * 1024 * 1024, "Core CLI")) != cli_sha:
            raise ValueError("Core CLI differs from its deployment SHA-256 pin")
        capture_doc = json.loads(capture, object_pairs_hook=unique_object)
        snapshot = capture_doc.get("snapshot") if isinstance(capture_doc, dict) else None
        nodes = snapshot.get("projectReferences", []) if isinstance(snapshot, dict) else None
        if not isinstance(nodes, list):
            raise ValueError("capture project graph is malformed")
        if any(node_has_analyzers(node) for node in nodes):
            raise ValueError("root-only generator-route refuses analyzer-bearing ProjectReference nodes")
        for output in (args.attached_capture_output, args.request_output, args.receipt_output):
            if (output.exists() or output.is_symlink() or not output.parent.is_dir() or
                output.parent.resolve(strict=True) != output.parent):
                raise ValueError("all route outputs must be distinct new files in existing directories")
        if len({args.attached_capture_output, args.request_output, args.receipt_output}) != 3:
            raise ValueError("route outputs must be distinct")

        with tempfile.TemporaryDirectory(prefix="cwhls-route-", dir=args.work_root) as temporary:
            work = Path(temporary)
            os.chmod(work, 0o700)
            cap = work / "capture.json"
            ctx = work / "context.json"
            hpins = work / "host-pins.json"
            req = work / "generator-request.json"
            manifest = work / "manifest.json"
            attestation = work / "attestation.json"
            attached = work / "attached-capture.json"
            final_request = work / "request.json"
            shutil.copyfile(args.capture, cap)
            shutil.copyfile(args.context, ctx)
            shutil.copyfile(args.host_pins, hpins)
            req_result = run_json([str(args.dotnet), str(args.core_cli), "csharp-hls", "generator-request",
                "--capture", str(cap), "--capture-sha256", capture_sha,
                "--pins", str(hpins), "--output", str(req)])
            req_bytes = read_bytes(req, MAX_CAPTURE, "frozen generator request")
            req_sha = sha(req_bytes)
            if req_result.get("status") != "GeneratorRequestCreated" or req_result.get("requestDocumentSha256") != req_sha:
                raise ValueError("Core generator-request response does not bind its frozen output")
            input_sha = digest(req_result.get("inputSnapshotSha256", ""), "input snapshot SHA-256")
            request_digest = digest(req_result.get("requestDigest", ""), "generator request digest")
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
            manifest_bytes = read_bytes(manifest, MAX_CAPTURE, "generator manifest")
            attestation_bytes = read_bytes(attestation, 1024 * 1024, "generator attestation")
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
                manifest_doc.get("sandboxRequestSha256") != req_sha):
                raise ValueError("generator manifest source list is malformed or exceeds its bound")
            observed_count = len(sources)
            if (attestation_doc.get("generatedSourceCount") != observed_count or
                observe.get("generatedSourceCount") != observed_count or
                observe.get("zeroOutputObserved") != (observed_count == 0) or
                manifest_doc.get("inputSnapshotSha256") != input_sha or
                manifest_doc.get("evidence") != "StructuralOnly" or
                manifest_doc.get("execution") != "NotEstablished"):
                raise ValueError("generator observation count, snapshot or evidence state is inconsistent")
            attached_result = run_json([str(args.dotnet), str(args.core_cli), "csharp-hls", "attach-generated",
                "--capture", str(cap), "--capture-sha256", capture_sha,
                "--request", str(req), "--request-sha256", req_sha,
                "--manifest", str(manifest), "--manifest-sha256", manifest_sha,
                "--attestation", str(attestation), "--attestation-sha256", attestation_sha,
                "--trusted-public-key", str(args.trusted_public_key),
                "--trusted-public-key-sha256", pub_sha, "--trusted-key-id", args.signing_key_id,
                "--output", str(attached)])
            attached_bytes = read_bytes(attached, MAX_CAPTURE, "attached capture")
            attached_sha = sha(attached_bytes)
            if attached_result.get("outputSha256") != attached_sha:
                raise ValueError("Core attach-generated response does not bind its capture output")
            factory_result = run_json([str(args.dotnet), str(args.core_cli), "csharp-hls", "request-from-capture",
                "--capture", str(attached), "--capture-sha256", attached_sha,
                "--context", str(ctx), "--output", str(final_request)])
            request_bytes = read_bytes(final_request, MAX_CAPTURE, "final semantic request")
            final_sha = sha(request_bytes)
            if factory_result.get("status") != "Ready" or factory_result.get("requestSha256") != final_sha:
                raise ValueError("Core semantic factory response does not bind its final request")
            receipt = {
                "schema": SCHEMA,
                "status": "Ready",
                "captureSha256": capture_sha,
                "hostPinsSha256": pins_sha,
                "generatorRequestSha256": req_sha,
                "requestDigest": request_digest,
                "inputSnapshotSha256": input_sha,
                "manifestSha256": manifest_sha,
                "attestationSha256": attestation_sha,
                "attestationKeyId": args.signing_key_id,
                "trustedPublicKeySha256": pub_sha,
                "hostBudgetAttestationSha256": budget_sha,
                "isolationReceiptSha256": digest(attestation_doc["isolationReceiptSha256"], "isolation receipt SHA-256"),
                "generatedSourceCount": observed_count,
                "zeroOutputObserved": observed_count == 0,
                "evidence": observe.get("evidence"),
                "execution": observe.get("execution"),
                "attachedCaptureSha256": attached_sha,
                "finalHlsRequestSha256": final_sha,
                "producerImageSha256": producer_sha,
                "producerSourceSnapshotSha256": source_sha,
            }
            if receipt["evidence"] != "StructuralOnly" or receipt["execution"] != "NotEstablished":
                raise ValueError("route attempted to elevate generator evidence beyond StructuralOnly/NotEstablished")
            receipt_bytes = (json.dumps(receipt, ensure_ascii=False, separators=(",", ":")) + "\n").encode("utf-8")
            if len(receipt_bytes) > MAX_RECEIPT:
                raise ValueError("generator route receipt exceeds its 32 KiB bound")
            created = []
            try:
                atomic_new(args.attached_capture_output, attached_bytes)
                created.append(args.attached_capture_output)
                atomic_new(args.request_output, request_bytes)
                created.append(args.request_output)
                atomic_new(args.receipt_output, receipt_bytes)
                created.append(args.receipt_output)
            except Exception:
                for path in created:
                    try:
                        path.unlink()
                    except FileNotFoundError:
                        pass
                raise
        print(json.dumps({"status": "Ready", "code": "CWHLS4000",
            "attachedCaptureSha256": attached_sha, "finalHlsRequestSha256": final_sha,
            "receiptSha256": sha(receipt_bytes), "generatedSourceCount": receipt["generatedSourceCount"],
            "zeroOutputObserved": receipt["zeroOutputObserved"]}, separators=(",", ":")))
        return 0
    except (OSError, ValueError, TypeError, KeyError, AttributeError) as error:
        message = str(error).replace("\n", " ")[:768]
        print(json.dumps({"status": "Refused", "code": "CWHLS4001", "message": message},
                         separators=(",", ":")), file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
