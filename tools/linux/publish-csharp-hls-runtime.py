#!/usr/bin/env python3
"""Publish the self-contained Core C# HLS Linux runtime and its Studio lock."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import stat
import subprocess
import sys
import tempfile


LOCK_SCHEMA = "circuitweave.csharp-hls-runtime-lock/v1"
MAX_FILES = 1024
MAX_FILE_BYTES = 128 * 1024 * 1024
MAX_TOTAL_BYTES = 512 * 1024 * 1024


def sha256(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def source_snapshot(repo: Path) -> tuple[str, str]:
    head = subprocess.run(["git", "rev-parse", "HEAD"], cwd=repo, check=True,
                          stdout=subprocess.PIPE, text=True).stdout.strip()
    paths = subprocess.run(["git", "ls-files", "--cached", "--others", "--exclude-standard", "-z"],
                           cwd=repo, check=True, stdout=subprocess.PIPE).stdout.split(b"\0")
    rows = []
    for raw in paths:
        if not raw:
            continue
        relative = raw.decode("utf-8", errors="strict").replace("\\", "/")
        path = repo / Path(relative)
        info = path.lstat()
        if not stat.S_ISREG(info.st_mode):
            raise RuntimeError(f"source snapshot contains a non-regular input: {relative}")
        data = path.read_bytes()
        mode = stat.S_IMODE(info.st_mode) & 0o111
        rows.append((relative, len(data), sha256(data), mode))
    rows.sort(key=lambda row: row[0].encode("utf-8"))
    manifest = "circuitweave-csharp-hls-source-snapshot/v1\n" + "".join(
        f"{path}\t{length}\t{digest}\t{mode:o}\n" for path, length, digest, mode in rows)
    return head, sha256(manifest.encode("utf-8"))


def write_new(path: Path, data: bytes) -> None:
    with path.open("xb") as stream:
        stream.write(data)
        stream.flush()
        os.fsync(stream.fileno())


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repo", type=Path, default=Path(__file__).resolve().parents[2])
    parser.add_argument("--bundle-dir", required=True, type=Path,
                        help="new absolute output directory, outside the source repository")
    parser.add_argument("--configuration", choices=("Release",), default="Release")
    parser.add_argument("--dotnet", default="dotnet")
    args = parser.parse_args()

    try:
        repo = args.repo.resolve(strict=True)
        if not (repo / ".git").exists() or not (repo / "src/CircuitWeave.Cli/CircuitWeave.Cli.csproj").is_file():
            raise RuntimeError("--repo must be the Core git checkout containing CircuitWeave.Cli.csproj")
        if not args.bundle_dir.is_absolute():
            raise RuntimeError("--bundle-dir must be absolute")
        parent = args.bundle_dir.parent.resolve(strict=True)
        destination = parent / args.bundle_dir.name
        if destination.exists() or destination == repo or repo in destination.parents or destination in repo.parents:
            raise RuntimeError("bundle output must be a new directory outside the Core source checkout")
        if destination.name in ("", ".", ".."):
            raise RuntimeError("bundle directory must name a leaf directory")

        source_head, source_snapshot_sha256 = source_snapshot(repo)
        with tempfile.TemporaryDirectory(prefix="cw-csharp-hls-publish-", dir=parent) as temporary:
            stage = Path(temporary)
            runtime = stage / "runtime"
            project = repo / "src/CircuitWeave.Cli/CircuitWeave.Cli.csproj"
            subprocess.run([
                args.dotnet, "publish", str(project), "--configuration", args.configuration,
                "--runtime", "linux-x64", "--self-contained", "true",
                "--output", str(runtime), "/p:UseAppHost=true", "/p:PublishSingleFile=false",
                "/p:PublishTrimmed=false", "/p:DebugType=None", "/p:DebugSymbols=false",
                "/p:ContinuousIntegrationBuild=true"
            ], cwd=repo, check=True)

            # The root-only generator route is invoked from the separately pinned WSL
            # driver root. Keep every Python entrypoint in this locked package so a
            # deployment never falls back to helpers from a dirty source checkout.
            helper_paths = (
                "tools/linux/run-csharp-hls-generator-route.py",
                "tools/linux/run-csharp-hls-generator-observe.py",
                "tools/linux/issue-cgroup-v2-host-attestation.py",
            )
            for relative in helper_paths:
                source = repo / relative
                if not source.is_file() or source.is_symlink():
                    raise RuntimeError(f"required pinned generator helper is missing or linked: {relative}")
                target = runtime / relative
                target.parent.mkdir(parents=True, exist_ok=True)
                write_new(target, source.read_bytes())

            after_head, after_snapshot = source_snapshot(repo)
            if (after_head, after_snapshot) != (source_head, source_snapshot_sha256):
                raise RuntimeError("Core source snapshot changed while the Linux runtime was being published")
            if not (runtime / "CircuitWeave.Cli").is_file():
                raise RuntimeError("self-contained publish did not produce the locked CircuitWeave.Cli apphost")

            files = []
            total = 0
            for current, directories, names in os.walk(runtime, followlinks=False):
                directories.sort()
                names.sort()
                current_path = Path(current)
                for directory in directories:
                    if (current_path / directory).is_symlink():
                        raise RuntimeError(f"publish output contains an unsupported directory symlink: {current_path / directory}")
                for name in names:
                    path = current_path / name
                    info = path.lstat()
                    if not stat.S_ISREG(info.st_mode):
                        raise RuntimeError(f"publish output contains a non-regular file: {path}")
                    length = info.st_size
                    if length < 1 or length > MAX_FILE_BYTES:
                        raise RuntimeError(f"published file size is outside the Studio lock bound: {path}")
                    digest = sha256(path.read_bytes())
                    relative = path.relative_to(runtime).as_posix()
                    files.append({"path": relative, "bytes": length, "sha256": digest})
                    total += length
                    if len(files) > MAX_FILES or total > MAX_TOTAL_BYTES:
                        raise RuntimeError("published runtime exceeds Studio file-count or aggregate-size bounds")
            files.sort(key=lambda row: row["path"].encode("utf-8"))
            lock = {
                "schema": LOCK_SCHEMA,
                "producer": "CircuitWeave.Cli csharp-hls",
                "rid": "linux-x64",
                "selfContained": True,
                "sourceHead": source_head,
                "sourceSnapshotSha256": source_snapshot_sha256,
                "fileCount": len(files),
                "totalBytes": total,
                "files": files,
            }
            lock_bytes = (json.dumps(lock, ensure_ascii=False, separators=(",", ":")) + "\n").encode("utf-8")
            lock_path = stage / "csharp-hls-runtime-lock.json"
            write_new(lock_path, lock_bytes)
            os.replace(stage, destination)
            print(json.dumps({
                "status": "Published",
                "runtimeDirectory": str(destination / "runtime"),
                "lockFilePath": str(destination / "csharp-hls-runtime-lock.json"),
                "lockFileSha256": sha256(lock_bytes),
                "sourceHead": source_head,
                "sourceSnapshotSha256": source_snapshot_sha256,
                "fileCount": len(files),
                "totalBytes": total,
            }, separators=(",", ":")))
        return 0
    except (OSError, subprocess.CalledProcessError, RuntimeError, UnicodeError) as error:
        print(json.dumps({"status": "Refused", "code": "CWHLS4001", "message": str(error)}, separators=(",", ":")),
              file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
