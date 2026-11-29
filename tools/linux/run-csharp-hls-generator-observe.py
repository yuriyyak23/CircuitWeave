#!/usr/bin/env python3
"""Issue a cgroup budget assertion and observe generators in the same WSL namespace."""
import argparse
import hashlib
import os
from pathlib import Path
import secrets
import stat
import subprocess
import sys


def require_private_root(path: Path) -> None:
    path.mkdir(mode=0o700, parents=True, exist_ok=True)
    metadata = path.lstat()
    if not stat.S_ISDIR(metadata.st_mode) or metadata.st_uid != 0 or stat.S_IMODE(metadata.st_mode) & 0o077:
        raise RuntimeError(f"budget directory must be a root-owned private directory: {path}")


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dotnet", required=True, type=Path)
    parser.add_argument("--core-cli", required=True, type=Path)
    parser.add_argument("--core-cli-sha256", required=True)
    parser.add_argument("--request", required=True, type=Path)
    parser.add_argument("--request-sha256", required=True)
    parser.add_argument("--input-snapshot-sha256", required=True)
    parser.add_argument("--runtime-root", required=True, type=Path)
    parser.add_argument("--driver-root", required=True, type=Path)
    parser.add_argument("--bwrap", required=True, type=Path)
    parser.add_argument("--cgroup-root", required=True, type=Path)
    parser.add_argument("--staging-root", required=True, type=Path)
    parser.add_argument("--signing-key", required=True, type=Path)
    parser.add_argument("--signing-key-id", required=True)
    parser.add_argument("--attestation-output", required=True, type=Path)
    parser.add_argument("--manifest-output", required=True, type=Path)
    parser.add_argument("--budget-directory", type=Path, default=Path("/run/cw-roslyn-budget-attestations"))
    args = parser.parse_args()

    try:
        if os.geteuid() != 0:
            raise RuntimeError("run the generator observer as root inside the configured WSL distribution")
        for name in ("request_sha256", "input_snapshot_sha256"):
            value = getattr(args, name)
            if len(value) != 64 or any(ch not in "0123456789abcdefABCDEF" for ch in value):
                raise RuntimeError(f"--{name.replace('_', '-')} must be a SHA-256 digest")
        if len(args.core_cli_sha256) != 64 or any(ch not in "0123456789abcdefABCDEF" for ch in args.core_cli_sha256):
            raise RuntimeError("--core-cli-sha256 must be a SHA-256 digest")
        runtime_root = args.runtime_root.resolve(strict=True)
        dotnet = args.dotnet
        core_cli = args.core_cli
        if not dotnet.is_absolute() or dotnet.resolve(strict=True) != dotnet or not dotnet.is_file():
            raise RuntimeError("--dotnet must name a canonical regular file")
        if not core_cli.is_absolute() or core_cli.resolve(strict=True) != core_cli or not core_cli.is_file():
            raise RuntimeError("--core-cli must name a canonical regular file")
        if runtime_root not in dotnet.parents:
            raise RuntimeError("--dotnet must be beneath the externally pinned runtime root")
        core_sha = hashlib.sha256(core_cli.read_bytes()).hexdigest()
        if core_sha.lower() != args.core_cli_sha256.lower():
            raise RuntimeError("Core CLI SHA-256 differs from its external deployment pin")
        budget_directory = args.budget_directory
        require_private_root(budget_directory)
        require_private_root(args.staging_root)

        nonce = secrets.token_hex(16)
        budget = budget_directory / f"budget-{os.getpid()}-{nonce}.json"
        budget_pin = budget_directory / f"budget-{os.getpid()}-{nonce}.sha256"
        issuer = Path(__file__).with_name("issue-cgroup-v2-host-attestation.py")
        # The issuer emits a diagnostic JSON document on success. Keep it out of the
        # wrapper protocol stream, which reserves stdout for the pinned attestation
        # digest and the single Core observer response.
        subprocess.run([
            sys.executable, str(issuer), "--attestation", str(budget), "--pin", str(budget_pin)
        ], check=True, stdout=subprocess.DEVNULL)

        budget_bytes = budget.read_bytes()
        digest = hashlib.sha256(budget_bytes).hexdigest()
        pin_bytes = budget_pin.read_bytes()
        if pin_bytes != (digest + "\n").encode("ascii"):
            raise RuntimeError("issuer pin does not match the newly issued cgroup budget assertion")
        print(f"budgetAttestation={budget}", flush=True)
        print(f"budgetAttestationSha256={digest}", flush=True)

        command = [
            str(dotnet), str(core_cli), "csharp-hls", "generator-observe",
            "--request", str(args.request), "--request-sha256", args.request_sha256.lower(),
            "--input-snapshot-sha256", args.input_snapshot_sha256.lower(),
            "--runtime-root", str(args.runtime_root), "--driver-root", str(args.driver_root),
            "--bwrap", str(args.bwrap), "--cgroup-root", str(args.cgroup_root),
            "--staging-root", str(args.staging_root),
            "--host-budget-attestation", str(budget),
            "--host-budget-attestation-sha256", digest,
            "--signing-key", str(args.signing_key), "--signing-key-id", args.signing_key_id,
            "--attestation-output", str(args.attestation_output), "--output", str(args.manifest_output),
        ]
        return subprocess.run(command, check=False).returncode
    except (OSError, RuntimeError, subprocess.CalledProcessError) as error:
        print(f"generator observer refused: {error}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
